using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace Pos.Portal.Web;

/// <summary>
/// Mirror of <c>Pos.Core.LicenseEntitlement</c>. The website must not reference the POS domain projects,
/// so the payload is duplicated here and kept importable by two guards:
/// <c>PortalLicenseCompatibilityTests</c> signs an envelope with this record and verifies it through
/// <c>Pos.Core.SignedEnvelopeVerifier</c>, and asserts both records expose the same property names.
/// Property names and PascalCase serialization are part of the app's licence file format.
/// </summary>
public sealed record PortalLicenseEntitlement(
    string LicenseId,
    string Edition,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt,
    int OfflineGraceDays = 14,
    string CustomerId = "",
    string OrganizationId = "",
    string OrganizationName = "",
    IReadOnlyList<string>? Modules = null,
    int StoreLimit = 1,
    int DeviceLimit = 1,
    DateTimeOffset? SupportUntil = null,
    bool Perpetual = false,
    string LastPaidOrderReference = "")
{
    public IReadOnlyList<string> Modules { get; init; } = Modules ?? [];
}

/// <summary>Mirror of <c>Pos.Core.SignedEnvelope</c>: base64 payload plus a P-256 signature over it.</summary>
public sealed record PortalSignedEnvelope(string Payload, string Signature, string Algorithm = "ECDSA-P256-SHA256");

/// <summary>
/// Issues .bblicense files. The private key never lives in the repository: it is supplied through
/// <c>POS_LICENSE_PRIVATE_KEY_PEM</c> (or a secret file mounted by the host) and only P-256 keys are accepted,
/// because the app verifies with P-256 and rejects anything else.
/// </summary>
public sealed class PortalLicenseSigner
{
    const string PrivateKeyHeader = "-----BEGIN EC PRIVATE KEY-----";

    readonly PortalOptions _options;
    readonly SemaphoreSlim _gate = new(1, 1);
    ECDsa? _key;

    public PortalLicenseSigner(PortalOptions options) => _options = options;

    public static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = null,
        WriteIndented = false,
    };

    /// <summary>True when a signing key is configured; false only disables the purchase step.</summary>
    public bool CanIssue => !string.IsNullOrWhiteSpace(_options.LicensePrivateKeyPem);

    /// <summary>Public verifier key for the app's <c>POS_LICENSE_PUBLIC_KEY_PEM</c>, derived from the signing key.</summary>
    public string PublicKeyPem
    {
        get
        {
            var key = LoadKey();
            return key.ExportSubjectPublicKeyInfoPem();
        }
    }

    public PortalSignedEnvelope Sign(PortalLicenseEntitlement entitlement)
    {
        var key = LoadKey();
        var payload = JsonSerializer.SerializeToUtf8Bytes(entitlement, SerializerOptions);
        var signature = key.SignData(payload, HashAlgorithmName.SHA256);
        return new PortalSignedEnvelope(Convert.ToBase64String(payload), Convert.ToBase64String(signature));
    }

    /// <summary>Serializes a signed envelope exactly like the file the app imports at Hỗ trợ.</summary>
    public string CreateLicenseFile(PortalSignedEnvelope envelope) =>
        JsonSerializer.Serialize(envelope, SerializerOptions);

    /// <summary>
    /// Builds the entitlement for a paid order: perpetual one-time purchase, one year of support from
    /// the payment date, and the module/store/device limits published for the package.
    /// </summary>
    public PortalLicenseEntitlement BuildEntitlement(PortalOrder order, PortalPlan plan, DateTimeOffset issuedAt)
    {
        if (!string.IsNullOrWhiteSpace(order.SubscriptionId) || !string.IsNullOrWhiteSpace(order.BillingPeriod)
            || !string.IsNullOrWhiteSpace(order.AccountId))
            throw new InvalidOperationException("Đơn thuê bao không thể phát hành licence mua vĩnh viễn.");
        var supportUntil = issuedAt.AddYears(1);
        return new PortalLicenseEntitlement(
            LicenseId: "lic-" + order.Reference,
            Edition: plan.Code,
            IssuedAt: issuedAt,
            // The app requires ExpiresAt > IssuedAt; a perpetual licence is bounded by SupportUntil instead.
            ExpiresAt: issuedAt.AddYears(100),
            OfflineGraceDays: 14,
            CustomerId: "cus-" + order.Reference,
            OrganizationId: "",
            OrganizationName: order.OrganizationName,
            Modules: plan.IncludedModules,
            StoreLimit: plan.IncludedStores,
            DeviceLimit: plan.IncludedDevices,
            SupportUntil: supportUntil,
            Perpetual: true);
    }

    /// <summary>
    /// Issues one paid subscription period. This is not called by the legacy order-download
    /// route: caller must first establish account ownership and load the last signed period
    /// for the same subscription. The previous period's signature is verified inside this
    /// method. The provider-verified paid order fixes the plan and price.
    /// </summary>
    public PortalLicenseEntitlement BuildPaidSubscriptionPeriod(
        PortalOrder order, PortalSignedEnvelope? previousSigned = null)
    {
        PortalLicenseEntitlement? previous = null;
        if (previousSigned is not null)
        {
            if (previousSigned.Algorithm != "ECDSA-P256-SHA256")
                throw new InvalidDataException("Thuật toán licence trước không hợp lệ.");
            byte[] payload;
            byte[] signature;
            try
            {
                payload = Convert.FromBase64String(previousSigned.Payload);
                signature = Convert.FromBase64String(previousSigned.Signature);
            }
            catch (FormatException) { throw new InvalidDataException("Licence trước không hợp lệ."); }
            if (!LoadKey().VerifyData(payload, signature, HashAlgorithmName.SHA256))
                throw new InvalidDataException("Chữ ký licence trước không hợp lệ.");
            previous = JsonSerializer.Deserialize<PortalLicenseEntitlement>(payload)
                ?? throw new InvalidDataException("Nội dung licence trước không hợp lệ.");
        }
        if (!order.IsPaid || order.PaidAtUtc is null || string.IsNullOrWhiteSpace(order.AccountId)
            || string.IsNullOrWhiteSpace(order.SubscriptionId) || string.IsNullOrWhiteSpace(order.Reference))
            throw new InvalidOperationException("Chưa có đơn thuê bao đã thanh toán và liên kết tài khoản.");

        var plan = PortalPlanCatalog.Find(order.PlanCode)
            ?? throw new InvalidOperationException("Gói thuê bao không hợp lệ.");
        // Order amount is a snapshot of the offer accepted at checkout. Provider notification
        // compares against that snapshot; a later configuration change must not strand paid orders.
        var monthly = string.Equals(order.BillingPeriod, "monthly", StringComparison.Ordinal);
        var yearly = string.Equals(order.BillingPeriod, "yearly", StringComparison.Ordinal);
        if ((!monthly && !yearly) || order.AmountVnd < 1_000 || order.AmountVnd > 600_000_000)
            throw new InvalidOperationException("Số tiền hoặc kỳ thanh toán không hợp lệ.");
        var paidAt = order.PaidAtUtc.Value;
        if (order.CreatedAtUtc == DateTimeOffset.MinValue || paidAt < order.CreatedAtUtc
            || paidAt > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new InvalidOperationException("Thời gian thanh toán thuê bao không hợp lệ.");
        if (previous is not null && (previous.Perpetual
            || previous.LicenseId != "sub-" + order.SubscriptionId
            || previous.CustomerId != "cus-" + order.AccountId
            || previous.Edition != plan.Code
            || previous.LastPaidOrderReference == order.Reference
            || order.CreatedAtUtc <= previous.IssuedAt
            || previous.IssuedAt > paidAt))
            throw new InvalidOperationException("Không thể gia hạn bằng licence khác chủ, khác gói hoặc vĩnh viễn.");

        var startsAt = previous is not null && previous.ExpiresAt > paidAt ? previous.ExpiresAt : paidAt;
        var expiresAt = monthly ? startsAt.AddMonths(1) : startsAt.AddYears(1);
        return new PortalLicenseEntitlement(
            LicenseId: "sub-" + order.SubscriptionId,
            Edition: plan.Code,
            IssuedAt: paidAt,
            ExpiresAt: expiresAt,
            OfflineGraceDays: 7,
            CustomerId: "cus-" + order.AccountId,
            OrganizationId: previous?.OrganizationId ?? "",
            OrganizationName: order.OrganizationName,
            Modules: SubscriptionPlanModules.ForCode(plan.Code),
            StoreLimit: plan.IncludedStores,
            DeviceLimit: plan.IncludedDevices,
            SupportUntil: expiresAt,
            Perpetual: false,
            LastPaidOrderReference: order.Reference);
    }

    /// <summary>Signs for an order and returns the file content the buyer downloads.</summary>
    public string IssueLicenseFile(PortalOrder order, DateTimeOffset issuedAt)
    {
        var plan = PortalPlanCatalog.Find(order.PlanCode)
            ?? throw new InvalidOperationException($"Gói license '{order.PlanCode}' không còn trong bảng giá.");
        return CreateLicenseFile(Sign(BuildEntitlement(order, plan, issuedAt)));
    }

    /// <summary>
    /// Self-check used at startup: when the operator also configured the app's public key, a signature
    /// made with this private key must verify against it. A mismatch would silently ship unusable licences.
    /// </summary>
    public bool VerifyKeyPair()
    {
        if (string.IsNullOrWhiteSpace(_options.LicensePublicKeyPem)) return true;
        var envelope = Sign(new PortalLicenseEntitlement(
            "key-check", "mini", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1)));
        using var verifier = LoadPublicKey(_options.LicensePublicKeyPem);
        var payload = Convert.FromBase64String(envelope.Payload);
        var signature = Convert.FromBase64String(envelope.Signature);
        return verifier.VerifyData(payload, signature, HashAlgorithmName.SHA256);
    }

    public static ECDsa LoadPublicKey(string pem)
    {
        var key = ECDsa.Create();
        try
        {
            if (pem.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal))
            {
                using var certificate = X509Certificate2.CreateFromPem(pem);
                var publicKey = certificate.GetECDsaPublicKey()
                    ?? throw new InvalidDataException("Chứng chỉ license không chứa khóa ECDSA.");
                key.Dispose();
                return publicKey;
            }
            key.ImportFromPem(pem);
            return key;
        }
        catch (CryptographicException)
        {
            key.Dispose();
            throw new InvalidDataException("Khóa công khai license không hợp lệ.");
        }
    }

    ECDsa LoadKey()
    {
        if (_key is not null) return _key;
        _gate.Wait();
        try
        {
            if (_key is not null) return _key;
            if (!CanIssue) throw new InvalidOperationException("Chưa cấu hình khóa ký license.");
            var key = ECDsa.Create();
            try
            {
                key.ImportFromPem(_options.LicensePrivateKeyPem);
            }
            catch (CryptographicException)
            {
                key.Dispose();
                throw new InvalidOperationException("Khóa ký license (POS_LICENSE_PRIVATE_KEY_PEM) không hợp lệ.");
            }
            if (key.KeySize != 256)
            {
                key.Dispose();
                throw new InvalidOperationException("Khóa ký license phải là ECDSA P-256 để app xác minh được.");
            }
            _key = key;
            return _key;
        }
        finally { _gate.Release(); }
    }

    /// <summary>True when the configured value is a PEM private key rather than a pasted certificate or path.</summary>
    public static bool LooksLikePrivateKey(string value) =>
        value.Contains(PrivateKeyHeader, StringComparison.Ordinal)
        || value.Contains("-----BEGIN PRIVATE KEY-----", StringComparison.Ordinal);

    /// <summary>
    /// Reads a signing key from whatever the operator configured: PEM text or a path to a PEM file.
    /// </summary>
    public static string ResolvePrivateKey(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured)) return "";
        if (LooksLikePrivateKey(configured)) return configured;
        return File.Exists(configured) ? File.ReadAllText(configured) : configured;
    }
}
