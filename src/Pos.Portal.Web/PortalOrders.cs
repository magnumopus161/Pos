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

/// <summary>
/// One licence purchase. This is the only customer data the website owns: which package was bought,
/// how to reach the buyer, the payment state and the licence that was issued.
/// It intentionally holds no POS sales data, no store database and no app credentials.
/// </summary>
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
                _connection = connection;
            }
        }
        finally { _initializeGate.Release(); }
        return _connection;
    }

    /// <summary>Creates the order row, retrying when a generated reference or provider code collides.</summary>
    public async Task<PortalOrder> CreateAsync(PortalPlan plan, string buyerName, string buyerPhone, string buyerEmail,
        string organizationName, string paymentProvider, string? checkoutUrl)
    {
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
                AmountVnd = plan.OneTimePriceVnd,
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
                await connection.InsertAsync(order);
                return order;
            }
            catch (SQLiteException exception) when (exception.Result is SQLite3.Result.Constraint && attempt < 3)
            {
                // Reference / provider code collision: generate another pair.
            }
        }
        throw new InvalidOperationException("Không tạo được mã đơn hàng, vui lòng thử lại.");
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
