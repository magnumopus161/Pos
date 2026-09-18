using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace Pos.Core;

public enum ReleaseChannel { Pilot, Stable }
public enum LicenseState { Trial, Active, OfflineGrace, Expired, Invalid }
public enum StartupSafetyState { Ready, Blocked }

public sealed record SignedEnvelope(string Payload, string Signature, string Algorithm = "ECDSA-P256-SHA256");

public sealed record UpdateManifest(
    string Version,
    int Build,
    ReleaseChannel Channel,
    int MinimumSchemaVersion,
    string PackageUri,
    string PackageSha256,
    DateTimeOffset PublishedAt,
    DateTimeOffset ExpiresAt,
    string ReleaseNotes = "");

public sealed record LicenseEntitlement(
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
    bool Perpetual = false)
{
    public IReadOnlyList<string> Modules { get; init; } = Modules ?? [];
}

public sealed record LicensePlan(
    string Code,
    string Name,
    int OneTimePriceVnd,
    IReadOnlyList<string> IncludedModules,
    int IncludedStores = 1,
    int IncludedDevices = 1,
    int AnnualSupportPriceVnd = 0,
    string Description = "")
{
    public bool IncludesModule(string module) => IncludedModules.Contains(module, StringComparer.OrdinalIgnoreCase);
}

public static class LicenseModules
{
    public const string Sales = "sales";
    public const string Backup = "backup";
    public const string Tables = "tables";
    public const string Kitchen = "kitchen";
    public const string Inventory = "inventory";
    public const string Loyalty = "loyalty";
    public const string Promotions = "promotions";
    public const string Reports = "reports";
    public const string MultiBranchReports = "multi-branch-reports";
}

public static class LicensePlans
{
    public static readonly LicensePlan Mini = new("mini", "Pos Mini", 690_000,
        [LicenseModules.Sales, LicenseModules.Backup, LicenseModules.Reports], AnnualSupportPriceVnd: 290_000,
        Description: "Quán nhỏ bán tại quầy, mua một lần, chạy local/offline.");

    public static readonly LicensePlan Lite = new("lite", "Pos Lite", 990_000,
        [LicenseModules.Sales, LicenseModules.Backup, LicenseModules.Tables, LicenseModules.Reports], AnnualSupportPriceVnd: 390_000,
        Description: "Quán nhỏ cần bàn/khu vực cơ bản và backup an toàn.");

    public static readonly LicensePlan Standard = new("standard", "Pos Standard", 1_490_000,
        [LicenseModules.Sales, LicenseModules.Backup, LicenseModules.Tables, LicenseModules.Kitchen, LicenseModules.Promotions, LicenseModules.Reports], AnnualSupportPriceVnd: 590_000,
        Description: "Cafe/nhà hàng vừa cần bếp/bar, khuyến mãi và báo cáo vận hành.");

    public static readonly LicensePlan ProFnb = new("pro-fnb", "Pos Pro F&B", 2_490_000,
        [LicenseModules.Sales, LicenseModules.Backup, LicenseModules.Tables, LicenseModules.Kitchen, LicenseModules.Inventory, LicenseModules.Loyalty, LicenseModules.Promotions, LicenseModules.Reports, LicenseModules.MultiBranchReports],
        IncludedStores: 1, IncludedDevices: 2, AnnualSupportPriceVnd: 890_000,
        Description: "Quán vừa hoặc chuỗi nhỏ local-first cần kho, loyalty và tổng hợp báo cáo file.");

    public static IReadOnlyList<LicensePlan> All { get; } = [Mini, Lite, Standard, ProFnb];

    public static LicensePlan ByCode(string code) => All.FirstOrDefault(plan => string.Equals(plan.Code, code, StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException("Gói license không hợp lệ.");
}

public sealed record DistributionSettings(
    ReleaseChannel Channel = ReleaseChannel.Stable,
    string UpdateManifestUri = "",
    DateTimeOffset? DeferredUntil = null)
{
    public DistributionSettings Validate()
    {
        if (DeferredUntil is { } deferred && deferred > DateTimeOffset.UtcNow.AddDays(30))
            throw new InvalidOperationException("Chỉ được hoãn cập nhật tối đa 30 ngày.");
        if (!string.IsNullOrWhiteSpace(UpdateManifestUri)
            && (!Uri.TryCreate(UpdateManifestUri, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Địa chỉ cập nhật phải dùng HTTPS.");
        return this;
    }
}

public sealed record StartupSafetyStatus(
    StartupSafetyState State,
    DateTimeOffset CheckedAt,
    string Message,
    string? BackupPath = null,
    long RequiredBytes = 0,
    long AvailableBytes = 0);

public sealed record LicenseStatus(
    LicenseState State,
    DateTimeOffset CheckedAt,
    DateTimeOffset ValidUntil,
    int DaysRemaining,
    string Message,
    string? LicenseId = null,
    DateTimeOffset? LastOnlineValidation = null,
    string Edition = "",
    DateTimeOffset? SupportUntil = null,
    bool Perpetual = false,
    IReadOnlyList<string>? LicensedModules = null,
    int StoreLimit = 1,
    int DeviceLimit = 1)
{
    public bool CanStartSale => State is LicenseState.Trial or LicenseState.Active or LicenseState.OfflineGrace;
    public IReadOnlyList<string> LicensedModules { get; init; } = LicensedModules ?? [];
}

public sealed record PackageSignatureVerification(
    bool IsValid,
    string SignerSubject = "",
    string SignerThumbprint = "",
    string PackageIdentity = "",
    string PackageVersion = "",
    string Error = "");

public sealed record VerifiedUpdatePackage(
    string Path,
    string Sha256,
    long Size,
    UpdateManifest Manifest,
    string SignerSubject = "",
    string SignerThumbprint = "");

public sealed record UpdateStatus(
    ReleaseChannel Channel,
    string CurrentVersion,
    int CurrentBuild,
    UpdateManifest? AvailableUpdate,
    bool HasUnresolvedPayments,
    bool CanInstall,
    string Message,
    DateTimeOffset CheckedAt);

public sealed record DistributionStatus(
    string ApplicationVersion,
    int Build,
    int SchemaVersion,
    LicenseStatus License,
    UpdateStatus Update,
    StartupSafetyStatus StartupSafety);

public static class SignedEnvelopeVerifier
{
    public static T Verify<T>(SignedEnvelope envelope, string publicKeyPem)
    {
        if (!string.Equals(envelope.Algorithm, "ECDSA-P256-SHA256", StringComparison.Ordinal))
            throw new InvalidDataException("Thuật toán chữ ký không được hỗ trợ.");
        if (string.IsNullOrWhiteSpace(publicKeyPem)) throw new InvalidDataException("Chưa cấu hình khóa xác minh.");
        byte[] payload;
        byte[] signature;
        try
        {
            payload = Convert.FromBase64String(envelope.Payload);
            signature = Convert.FromBase64String(envelope.Signature);
        }
        catch (FormatException) { throw new InvalidDataException("Gói chữ ký không hợp lệ."); }
        ECDsa? key = null;
        X509Certificate2? certificate = null;
        try
        {
            if (publicKeyPem.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal))
            {
                certificate = X509Certificate2.CreateFromPem(publicKeyPem);
                key = certificate.GetECDsaPublicKey();
            }
            else
            {
                key = ECDsa.Create();
                key.ImportFromPem(publicKeyPem);
            }
        }
        catch (CryptographicException) { throw new InvalidDataException("Khóa xác minh không hợp lệ."); }
        using (certificate)
        using (key)
        {
            if (key is null || key.KeySize != 256 || !key.VerifyData(payload, signature, HashAlgorithmName.SHA256))
                throw new InvalidDataException("Chữ ký không hợp lệ.");
        }
        return JsonSerializer.Deserialize<T>(payload) ?? throw new InvalidDataException("Nội dung chữ ký không hợp lệ.");
    }

    public static SignedEnvelope SignForTesting<T>(T value, ECDsa privateKey)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(value);
        return new(Convert.ToBase64String(payload), Convert.ToBase64String(privateKey.SignData(payload, HashAlgorithmName.SHA256)));
    }
}

public static class LicensePolicy
{
    public static LicenseStatus Evaluate(
        LicenseEntitlement? entitlement,
        DateTimeOffset trialStartedAt,
        DateTimeOffset? lastOnlineValidation,
        DateTimeOffset lastObservedAt,
        DateTimeOffset now,
        int trialDays = 30)
    {
        var effectiveNow = now < lastObservedAt ? lastObservedAt : now;
        if (entitlement is null)
        {
            var trialUntil = trialStartedAt.AddDays(trialDays);
            var state = effectiveNow <= trialUntil ? LicenseState.Trial : LicenseState.Expired;
            return Status(state, effectiveNow, trialUntil, state == LicenseState.Trial ? "Đang dùng thử." : "Thời gian dùng thử đã hết.");
        }
        if (entitlement.Perpetual)
        {
            var supportUntil = entitlement.SupportUntil ?? entitlement.ExpiresAt;
            var message = supportUntil >= effectiveNow
                ? "Bản quyền mua một lần đang hoạt động."
                : "Bản quyền mua một lần vẫn sử dụng được; gói cập nhật/hỗ trợ đã hết hạn.";
            return Status(LicenseState.Active, effectiveNow, supportUntil >= effectiveNow ? supportUntil : effectiveNow, message,
                entitlement.LicenseId, lastOnlineValidation, entitlement);
        }
        if (effectiveNow <= entitlement.ExpiresAt)
            return Status(LicenseState.Active, effectiveNow, entitlement.ExpiresAt, "Bản quyền đang hoạt động.", entitlement.LicenseId, lastOnlineValidation, entitlement);
        var graceUntil = entitlement.ExpiresAt.AddDays(Math.Clamp(entitlement.OfflineGraceDays, 0, 3650));
        var graceState = effectiveNow <= graceUntil ? LicenseState.OfflineGrace : LicenseState.Expired;
        return Status(graceState, effectiveNow, graceUntil,
            graceState == LicenseState.OfflineGrace ? "Đang trong thời gian sử dụng ngoại tuyến." : "Bản quyền và thời gian ngoại tuyến đã hết.",
            entitlement.LicenseId, lastOnlineValidation, entitlement);
    }

    private static LicenseStatus Status(LicenseState state, DateTimeOffset now, DateTimeOffset until, string message,
        string? id = null, DateTimeOffset? validated = null, LicenseEntitlement? entitlement = null) =>
        new(state, now, until, Math.Max(0, (int)Math.Ceiling((until - now).TotalDays)), message, id, validated,
            entitlement?.Edition ?? "", entitlement?.SupportUntil, entitlement?.Perpetual ?? false,
            entitlement?.Modules, entitlement?.StoreLimit ?? 1, entitlement?.DeviceLimit ?? 1);
}

public interface IDistributionService
{
    Task<DistributionSettings> GetSettingsAsync(CancellationToken cancellationToken = default);
    Task SetSettingsAsync(DistributionSettings settings, CancellationToken cancellationToken = default);
    Task<DistributionStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    Task<UpdateStatus> CheckForUpdatesAsync(CancellationToken cancellationToken = default);
    Task<VerifiedUpdatePackage> DownloadVerifiedUpdateAsync(CancellationToken cancellationToken = default);
    Task<LicenseStatus> ImportLicenseAsync(SignedEnvelope envelope, CancellationToken cancellationToken = default);
    Task DeferUpdateAsync(DateTimeOffset until, CancellationToken cancellationToken = default);
}

public sealed class AuthorizedDistributionService(IDistributionService inner, AuthSession auth) : IDistributionService
{
    public Task<DistributionSettings> GetSettingsAsync(CancellationToken cancellationToken = default)
    {
        RequireRead();
        return inner.GetSettingsAsync(cancellationToken);
    }

    public Task<DistributionStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        RequireRead();
        return inner.GetStatusAsync(cancellationToken);
    }

    public Task SetSettingsAsync(DistributionSettings settings, CancellationToken cancellationToken = default)
    {
        RequireManage();
        return inner.SetSettingsAsync(settings, cancellationToken);
    }

    public Task<UpdateStatus> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        RequireManage();
        return inner.CheckForUpdatesAsync(cancellationToken);
    }

    public Task<VerifiedUpdatePackage> DownloadVerifiedUpdateAsync(CancellationToken cancellationToken = default)
    {
        RequireManage();
        return inner.DownloadVerifiedUpdateAsync(cancellationToken);
    }

    public Task<LicenseStatus> ImportLicenseAsync(SignedEnvelope envelope, CancellationToken cancellationToken = default)
    {
        RequireManage();
        return inner.ImportLicenseAsync(envelope, cancellationToken);
    }

    public Task DeferUpdateAsync(DateTimeOffset until, CancellationToken cancellationToken = default)
    {
        RequireManage();
        return inner.DeferUpdateAsync(until, cancellationToken);
    }

    private void RequireRead()
    {
        if (!auth.HasPermission(PosPermission.SalesAccess)
            && !auth.HasPermission(PosPermission.SupportDiagnostics)
            && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
    }

    private void RequireManage()
    {
        if (!auth.HasPermission(PosPermission.SupportDiagnostics)
            && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
    }
}
