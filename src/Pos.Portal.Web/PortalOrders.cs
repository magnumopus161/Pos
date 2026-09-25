using System.Globalization;
using System.Security.Cryptography;
using SQLite;

namespace Pos.Portal.Web;

public enum PortalOrderState
{
    /// <summary>Order created, no confirmed payment yet.</summary>
    AwaitingPayment,

    /// <summary>Payment confirmed; the licence can be downloaded.</summary>
    Paid,

    /// <summary>Provider reported a different amount than the published price; needs an operator.</summary>
    AmountMismatch,

    Cancelled,
}

/// <summary>Paid subscription periods, stored atomically with the signed order receipt.</summary>
[Table("subscription_periods")]
public sealed class PortalSubscriptionPeriod
{
    [PrimaryKey, AutoIncrement] public int Id { get; set; }
    [Indexed(Unique = true)] public string OrderReference { get; set; } = "";
    public string SubscriptionId { get; set; } = "";
    public string AccountId { get; set; } = "";
    public string LicenseJson { get; set; } = "";
    public string StartsAt { get; set; } = "";
    public string ExpiresAt { get; set; } = "";
}

/// <summary>A website order; holds buyer contact and signed licence, never POS sales data.</summary>
[Table("orders")]
public sealed class PortalOrder
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    /// <summary>Human reference the buyer uses to look the order up, for example POS-7K2M4Q.</summary>
    [Indexed(Unique = true)]
    public string Reference { get; set; } = "";

    /// <summary>Numeric code handed to the payment provider (PayOS requires a unique number).</summary>
    [Indexed(Unique = true)]
    public long ProviderOrderCode { get; set; }

    public string PlanCode { get; set; } = "";
    public string PlanName { get; set; } = "";
    public int AmountVnd { get; set; }

    public string BuyerName { get; set; } = "";
    public string BuyerPhone { get; set; } = "";
    public string BuyerEmail { get; set; } = "";
    public string OrganizationName { get; set; } = "";
    public int DeviceLimit { get; set; } = 1;

    // Subscription-only snapshots. Old rows/defaults remain perpetual purchases. New paid
    // periods must be owned by a verified account before they can be offered at checkout.
    public string AccountId { get; set; } = "";
    public string SubscriptionId { get; set; } = "";
    public string BillingPeriod { get; set; } = "";

    public PortalOrderState State { get; set; } = PortalOrderState.AwaitingPayment;

    /// <summary>Secret that authorises the licence download once the order is paid.</summary>
    public string DownloadToken { get; set; } = "";

    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string? PaidAt { get; set; }

    public string PaymentProvider { get; set; } = "";
    public string? ProviderCheckoutUrl { get; set; }
    public string? ProviderPaymentLinkId { get; set; }
    public string? ProviderTransactionReference { get; set; }

    /// <summary>Signed .bblicense json, stored once so re-downloads and later key rotation stay stable.</summary>
    public string? LicenseJson { get; set; }
    public string? LicenseIssuedAt { get; set; }

    public string? OperatorNote { get; set; }

    [Ignore] public DateTimeOffset CreatedAtUtc => Parse(CreatedAt);
    [Ignore] public DateTimeOffset? PaidAtUtc => string.IsNullOrWhiteSpace(PaidAt) ? null : Parse(PaidAt!);
    [Ignore] public bool IsPaid => State == PortalOrderState.Paid;
    [Ignore] public bool PaymentPending => State == PortalOrderState.AwaitingPayment;

    static DateTimeOffset Parse(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : DateTimeOffset.MinValue;
}

/// <summary>Order storage. SQLite file, one per website instance, written only through this type.</summary>
public sealed class PortalOrderStore(PortalOptions options)
{
    static readonly string[] ReferenceAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ".Select(c => c.ToString()).ToArray();

    readonly SemaphoreSlim _initializeGate = new(1, 1);
    SQLiteAsyncConnection? _connection;

    async Task<SQLiteAsyncConnection> ConnectionAsync()
    {
        if (_connection is not null) return _connection;
        await _initializeGate.WaitAsync();
        try
        {
            if (_connection is null)
            {
                var path = options.OrdersDatabasePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var connection = new SQLiteAsyncConnection(path);
                await connection.CreateTableAsync<PortalOrder>();
                await connection.CreateTableAsync<PortalSubscriptionPeriod>();
                _connection = connection;
            }
        }
        finally { _initializeGate.Release(); }
        return _connection;
    }

    /// <summary>Creates the order row, retrying when a generated reference or provider code collides.</summary>
    public async Task<PortalOrder> CreateAsync(PortalPlan plan, string buyerName, string buyerPhone, string buyerEmail,
        string organizationName, string paymentProvider, string? checkoutUrl,
        string accountId = "", string subscriptionId = "", string billingPeriod = "", int? periodAmountVnd = null)
    {
        var tagged = !string.IsNullOrWhiteSpace(accountId) || !string.IsNullOrWhiteSpace(subscriptionId)
            || !string.IsNullOrWhiteSpace(billingPeriod) || periodAmountVnd is not null;
        if (tagged && (string.IsNullOrWhiteSpace(accountId) || string.IsNullOrWhiteSpace(subscriptionId)
            || billingPeriod is not ("monthly" or "yearly") || periodAmountVnd is null or <= 0
            || paymentProvider != PortalOptions.PayOsProvider))
            throw new InvalidOperationException("Thiếu thông tin kỳ thanh toán thuê bao/PayOS.");
        var connection = await ConnectionAsync();
        var now = DateTimeOffset.UtcNow.ToString("O");
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var order = new PortalOrder
            {
                Reference = NewReference(),
                ProviderOrderCode = NewProviderOrderCode(),
                PlanCode = plan.Code,
                PlanName = plan.Name,
                AmountVnd = periodAmountVnd ?? plan.OneTimePriceVnd,
                AccountId = accountId,
                SubscriptionId = subscriptionId,
                BillingPeriod = billingPeriod,
                BuyerName = buyerName,
                BuyerPhone = buyerPhone,
                BuyerEmail = buyerEmail,
                OrganizationName = organizationName,
                DeviceLimit = plan.IncludedDevices,
                State = PortalOrderState.AwaitingPayment,
                DownloadToken = NewToken(32),
                CreatedAt = now,
                UpdatedAt = now,
                PaymentProvider = paymentProvider,
                ProviderCheckoutUrl = checkoutUrl,
            };
            try
            {
                if (!string.IsNullOrWhiteSpace(subscriptionId))
                {
                    await connection.RunInTransactionAsync(db =>
                    {
                        if (db.Table<PortalOrder>().Any(existing => existing.SubscriptionId == subscriptionId
                            && existing.State == PortalOrderState.AwaitingPayment))
                            throw new InvalidOperationException("Thuê bao đã có đơn chờ thanh toán; kiểm tra đơn hiện tại trước khi tạo link mới.");
                        db.Insert(order);
                    });
                }
                else await connection.InsertAsync(order);
                return order;
            }
            catch (SQLiteException exception) when (exception.Result is SQLite3.Result.Constraint && attempt < 3)
            {
                // Reference / provider code collision: generate another pair.
            }
        }
        throw new InvalidOperationException("Không tạo được mã đơn hàng, vui lòng thử lại.");
    }

    /// <summary>Returns true only for a subscription with a committed period owned by this account.</summary>
    public async Task<bool> IsSubscriptionOwnedByAsync(string subscriptionId, string accountId)
    {
        if (string.IsNullOrWhiteSpace(subscriptionId)) return false;
        var db = await ConnectionAsync();
        var first = await db.Table<PortalSubscriptionPeriod>()
            .Where(p => p.SubscriptionId == subscriptionId).FirstOrDefaultAsync();
        return first is not null && first.AccountId == accountId;
    }

    /// <summary>Persist a paid period exactly once in the same transaction as the order.
    /// Never trust the browser redirect or a previously fetched licence for renewal ordering.</summary>
    public async Task<PortalSubscriptionPeriod> CommitPaidPeriodAsync(long providerOrderCode, int amount,
        string? paymentLinkId, string? transactionReference, PortalLicenseSigner signer)
    {
        var connection = await ConnectionAsync();
        PortalSubscriptionPeriod? result = null;
        await connection.RunInTransactionAsync(db =>
        {
            var order = db.Table<PortalOrder>().FirstOrDefault(o => o.ProviderOrderCode == providerOrderCode)
                ?? throw new InvalidOperationException("Không tìm thấy đơn thuê bao.");
            if (string.IsNullOrWhiteSpace(order.AccountId) || string.IsNullOrWhiteSpace(order.SubscriptionId)
                || string.IsNullOrWhiteSpace(order.BillingPeriod))
                throw new InvalidOperationException("Đơn không thuộc thuê bao.");
            if (order.AmountVnd != amount)
                throw new InvalidOperationException("Sai số tiền thuê bao.");
            var existing = db.Table<PortalSubscriptionPeriod>().FirstOrDefault(p => p.OrderReference == order.Reference);
            if (existing is not null)
            {
                result = existing;
                return;
            }
            if (!order.PaymentPending)
                throw new InvalidOperationException("Đơn thuê bao không còn chờ thanh toán.");
            var previous = db.Table<PortalSubscriptionPeriod>().Where(p => p.SubscriptionId == order.SubscriptionId)
                .OrderByDescending(p => p.Id).FirstOrDefault();
            if (previous is not null && previous.AccountId != order.AccountId)
                throw new InvalidOperationException("Thuê bao không thuộc tài khoản này.");
            order.State = PortalOrderState.Paid;
            order.PaidAt = DateTimeOffset.UtcNow.ToString("O");
            order.UpdatedAt = order.PaidAt;
            order.ProviderPaymentLinkId = paymentLinkId;
            order.ProviderTransactionReference = transactionReference;
            PortalSignedEnvelope? previousSigned = previous is null ? null
                : System.Text.Json.JsonSerializer.Deserialize<PortalSignedEnvelope>(previous.LicenseJson)
                    ?? throw new InvalidDataException("Licence kỳ trước không hợp lệ.");
            var entitlement = signer.BuildPaidSubscriptionPeriod(order, previousSigned);
            var licenseJson = signer.CreateLicenseFile(signer.Sign(entitlement));
            var period = new PortalSubscriptionPeriod
            {
                AccountId = order.AccountId, SubscriptionId = order.SubscriptionId,
                OrderReference = order.Reference, LicenseJson = licenseJson,
                StartsAt = (previous is not null && DateTimeOffset.Parse(previous.ExpiresAt) > order.PaidAtUtc
                    ? previous.ExpiresAt : order.PaidAt!),
                ExpiresAt = entitlement.ExpiresAt.ToString("O"),
            };
            order.LicenseJson = licenseJson;
            order.LicenseIssuedAt = order.PaidAt;
            db.Update(order);
            db.Insert(period);
            result = period;
        });
        return result!;
    }

    /// <summary>Retrieve only a committed period belonging to the verified session's account.
    /// Never select by reference alone at an account download boundary.</summary>
    public async Task<IReadOnlyList<PortalOrder>> ListAccountOrdersAsync(string accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId)) return [];
        var db = await ConnectionAsync();
        return await db.Table<PortalOrder>().Where(o => o.AccountId == accountId)
            .OrderByDescending(o => o.CreatedAt).Take(50).ToListAsync();
    }

    public async Task<PortalSubscriptionPeriod?> FindOwnedPeriodAsync(string accountId, string reference)
    {
        if (string.IsNullOrWhiteSpace(accountId)) return null;
        var normalized = NormalizeReference(reference);
        if (string.IsNullOrWhiteSpace(normalized)) return null;
        var db = await ConnectionAsync();
        return await db.Table<PortalSubscriptionPeriod>()
            .Where(p => p.AccountId == accountId && p.OrderReference == normalized)
            .FirstOrDefaultAsync();
    }

    public async Task<PortalOrder?> FindByReferenceAsync(string reference)
    {
        var normalized = NormalizeReference(reference);
        if (string.IsNullOrEmpty(normalized)) return null;
        var connection = await ConnectionAsync();
        return await connection.Table<PortalOrder>().Where(order => order.Reference == normalized).FirstOrDefaultAsync();
    }

    public async Task<PortalOrder?> FindByProviderOrderCodeAsync(long providerOrderCode)
    {
        var connection = await ConnectionAsync();
        return await connection.Table<PortalOrder>().Where(order => order.ProviderOrderCode == providerOrderCode).FirstOrDefaultAsync();
    }

    public async Task<PortalOrder?> FindByDownloadTokenAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var connection = await ConnectionAsync();
        return await connection.Table<PortalOrder>().Where(order => order.DownloadToken == token).FirstOrDefaultAsync();
    }

    public async Task<IReadOnlyList<PortalOrder>> ListAsync(int take = 50)
    {
        var connection = await ConnectionAsync();
        var orders = await connection.Table<PortalOrder>().OrderByDescending(order => order.Id).Take(take).ToListAsync();
        return orders;
    }

    /// <summary>
    /// Marks the order paid exactly once. The conditional update is what makes duplicate provider
    /// webhooks safe: the second call reports <c>false</c> and nothing is re-issued.
    /// </summary>
    public async Task<bool> TryMarkPaidAsync(long providerOrderCode, string? paymentLinkId, string? transactionReference)
    {
        var connection = await ConnectionAsync();
        var now = DateTimeOffset.UtcNow.ToString("O");
        var affected = await connection.ExecuteAsync(
            """
            UPDATE orders
               SET State = ?, PaidAt = ?, UpdatedAt = ?, ProviderPaymentLinkId = ?, ProviderTransactionReference = ?
             WHERE ProviderOrderCode = ? AND State = ?
               AND (SubscriptionId IS NULL OR SubscriptionId = '')
               AND (BillingPeriod IS NULL OR BillingPeriod = '')
            """,
            (int)PortalOrderState.Paid, now, now, paymentLinkId, transactionReference, providerOrderCode,
            (int)PortalOrderState.AwaitingPayment);
        return affected == 1;
    }

    /// <summary>Flags a payment whose amount does not match the published price.</summary>
    public async Task<bool> TryMarkAmountMismatchAsync(long providerOrderCode, string note)
    {
        var connection = await ConnectionAsync();
        var now = DateTimeOffset.UtcNow.ToString("O");
        var affected = await connection.ExecuteAsync(
            "UPDATE orders SET State = ?, UpdatedAt = ?, OperatorNote = ? WHERE ProviderOrderCode = ? AND State = ?",
            (int)PortalOrderState.AmountMismatch, now, note, providerOrderCode, (int)PortalOrderState.AwaitingPayment);
        return affected == 1;
    }

    /// <summary>Only persist the provider URL; a full stale order update after a fast webhook
    /// would overwrite Paid/LicenseJson and lose the committed period.</summary>
    public async Task SetCheckoutUrlAsync(long providerOrderCode, string checkoutUrl)
    {
        var connection = await ConnectionAsync();
        await connection.ExecuteAsync(
            "UPDATE orders SET ProviderCheckoutUrl = ?, UpdatedAt = ? WHERE ProviderOrderCode = ?",
            checkoutUrl, DateTimeOffset.UtcNow.ToString("O"), providerOrderCode);
    }

    public async Task UpdateAsync(PortalOrder order)
    {
        order.UpdatedAt = DateTimeOffset.UtcNow.ToString("O");
        var connection = await ConnectionAsync();
        await connection.UpdateAsync(order);
    }

    /// <summary>Stores the issued licence once; the conditional update keeps concurrent downloads consistent.</summary>
    public async Task AttachLicenseAsync(int orderId, string licenseJson, DateTimeOffset issuedAt)
    {
        var connection = await ConnectionAsync();
        await connection.ExecuteAsync(
            "UPDATE orders SET LicenseJson = ?, LicenseIssuedAt = ?, UpdatedAt = ? WHERE Id = ? AND LicenseJson IS NULL",
            licenseJson, issuedAt.ToString("O"), DateTimeOffset.UtcNow.ToString("O"), orderId);
    }

    /// <summary>Last order for a phone number, used by the "tra cứu đơn" page.</summary>
    public async Task<IReadOnlyList<PortalOrder>> ListForPhoneAsync(string phone)
    {
        var normalized = NormalizePhone(phone);
        if (string.IsNullOrEmpty(normalized)) return [];
        var connection = await ConnectionAsync();
        return await connection.Table<PortalOrder>().Where(order => order.BuyerPhone == normalized)
            .OrderByDescending(order => order.Id).Take(10).ToListAsync();
    }

    public static string NormalizeReference(string? reference) =>
        (reference ?? "").Trim().ToUpperInvariant().Replace(" ", "");

    public static string NormalizePhone(string? phone) =>
        new((phone ?? "").Where(char.IsDigit).ToArray());

    static string NewReference() => "POS-" + NewToken(6, ReferenceAlphabet);

    static long NewProviderOrderCode() =>
        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 100 + RandomNumberGenerator.GetInt32(100);

    static string NewToken(int length, string[]? alphabet = null)
    {
        alphabet ??= "0123456789abcdef".Select(c => c.ToString()).ToArray();
        var buffer = new char[length];
        for (var index = 0; index < length; index++)
            buffer[index] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)][0];
        return new string(buffer);
    }
}
