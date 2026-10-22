namespace Pos.Core;

public enum PaymentMethod
{
    Cash = 0,
    Card = 1,
    QrTransfer = 2,
    Combined = 4,
    DepositCredit = 5,
    ExternalOnline = 6,
}

public static class PaymentMethods
{
    private const int RemovedWalletValue = 3;
    public static PaymentMethod Normalize(PaymentMethod method) =>
        (int)method == RemovedWalletValue ? PaymentMethod.QrTransfer : method;
}

public enum PaymentSessionStatus { Draft, AwaitingPayment, PartiallyPaid, Paid }
public enum PaymentLineStatus { Pending, Succeeded, Failed, Cancelled, Expired, Unknown }
public enum PaymentAttemptStatus { Created, Pending, Succeeded, Failed, Cancelled, Expired, Unknown }
public enum PaymentConfirmationSource { Cash, Provider, Manual }
public enum PaymentVerificationLevel { Unverified, ProviderApi, SignedWebhook }
public enum EdcMode { Independent, Integrated }

public sealed record PaymentSettings(
    bool CashEnabled = true,
    bool QrEnabled = false,
    bool CardEnabled = true,
    bool SplitCashQrEnabled = false,
    EdcMode CardMode = EdcMode.Independent,
    string QrProvider = "PayOS",
    string QrMerchantAccount = "",
    bool AutoOpenCashDrawer = false,
    string ProviderApiBaseUrl = "https://api-merchant.payos.vn",
    string ProviderApiTokenReference = "",
    string ProviderBankAccountId = "",
    string ProviderMerchantAccountReference = "",
    string ProviderBankCode = "",
    string ProviderWebhookSecretReference = "")
{
    public bool IsEnabled(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => CashEnabled,
        PaymentMethod.QrTransfer => QrEnabled,
        PaymentMethod.Card => CardEnabled,
        PaymentMethod.Combined => SplitCashQrEnabled && CashEnabled && QrEnabled,
        PaymentMethod.DepositCredit => true,
        _ => false
    };

    public PaymentSettings Validate()
    {
        if (!CashEnabled && !QrEnabled && !CardEnabled)
            throw new InvalidOperationException("Phải bật ít nhất một phương thức thanh toán.");
        if (SplitCashQrEnabled && (!CashEnabled || !QrEnabled))
            throw new InvalidOperationException("Thanh toán kết hợp chỉ khả dụng khi bật cả tiền mặt và QR PayOS.");
        if (!string.Equals(QrProvider, "PayOS", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Ứng dụng chỉ hỗ trợ QR PayOS.");
        if (!QrEnabled) return this;
        if (!IsTrustedHttpsUri(ProviderApiBaseUrl, "api-merchant.payos.vn"))
            throw new InvalidOperationException("PayOS API phải dùng HTTPS trên miền api-merchant.payos.vn.");
        if (string.IsNullOrWhiteSpace(ProviderBankAccountId)
            || !string.Equals(ProviderApiTokenReference, PayOsCredentialReferences.ApiKey, StringComparison.Ordinal)
            || !string.Equals(ProviderMerchantAccountReference, PayOsCredentialReferences.ChecksumKey, StringComparison.Ordinal))
            throw new InvalidOperationException("Cấu hình Client ID hoặc thông tin kết nối PayOS không hợp lệ.");
        return this;
    }

    private static bool IsTrustedHttpsUri(string value, string host) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase)
        && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo)
        && uri.AbsolutePath == "/"
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment);


}

public sealed record PaymentProviderRequest(string OrderCode, decimal Amount, string Currency, string IdempotencyKey);
public sealed record PaymentProviderResult(PaymentAttemptStatus Status, string ProviderReference, string ProviderTransactionId = "", string QrPayload = "", DateTimeOffset? ExpiresAt = null, string FailureCode = "", string FailureMessage = "", decimal? Amount = null, string Currency = "VND", IReadOnlyDictionary<string, string>? SafeMetadata = null, PaymentVerificationLevel Verification = PaymentVerificationLevel.Unverified)
{
    public IReadOnlyDictionary<string, string> SafeMetadata { get; init; } = SafeMetadata ?? new Dictionary<string, string>();
}

public interface IPaymentProvider
{
    string Key { get; }
    Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default);
    Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default);
    Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default);
}

public interface IPaymentSecretResolver
{
    string Resolve(string reference);
}

public interface IProtectedCredentialStore
{
    bool IsConfigured(string reference);
    Task SaveAsync(string reference, string value, CancellationToken cancellationToken = default);
    Task DeleteAsync(string reference, CancellationToken cancellationToken = default);
}

public static class PayOsCredentialReferences
{
    public const string ApiKey = "PAYOS_PAYMENT_API_KEY";
    public const string ChecksumKey = "PAYOS_PAYMENT_CHECKSUM_KEY";
}

public sealed record PaymentConfigurationAudit(
    string Id,
    string ActorId,
    string ActorName,
    DateTimeOffset OccurredAt,
    string Action,
    string Provider,
    bool CredentialsChanged);

public interface IPaymentConfigurationAuditStore
{
    Task AppendAsync(PaymentConfigurationAudit entry, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PaymentConfigurationAudit>> LatestAsync(int limit = 20, CancellationToken cancellationToken = default);
}

public sealed class PaymentConfigurationService(
    ISettingsStore settings,
    IProtectedCredentialStore credentials,
    IPaymentConfigurationAuditStore audit,
    AuthSession auth) : IPaymentConfigurationService
{
    public Task<bool> PayOsCredentialsConfiguredAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(PayOsCredentialsConfigured);

    public bool PayOsCredentialsConfigured => credentials.IsConfigured(PayOsCredentialReferences.ApiKey)
        && credentials.IsConfigured(PayOsCredentialReferences.ChecksumKey);

    public async Task SaveAsync(
        PaymentSettings requested,
        string apiKey,
        string checksumKey,
        string administratorPassword,
        CancellationToken cancellationToken = default)
    {
        EnsureAdministrator(administratorPassword);
        var changesCredentials = !string.IsNullOrWhiteSpace(apiKey) || !string.IsNullOrWhiteSpace(checksumKey);
        if (changesCredentials && (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(checksumKey)))
            throw new InvalidOperationException("Nhập đầy đủ API Key và Checksum Key PayOS.");
        var hasCredentials = changesCredentials || PayOsCredentialsConfigured;
        if (requested.QrEnabled && !hasCredentials)
            throw new InvalidOperationException("Chưa lưu API Key và Checksum Key PayOS trên máy này.");

        var normalized = requested with
        {
            QrProvider = "PayOS",
            QrMerchantAccount = "",
            ProviderApiTokenReference = hasCredentials ? PayOsCredentialReferences.ApiKey : "",
            ProviderMerchantAccountReference = hasCredentials ? PayOsCredentialReferences.ChecksumKey : "",
            ProviderBankCode = "",
            ProviderWebhookSecretReference = "",
        };
        normalized.Validate();

        if (changesCredentials)
        {
            await credentials.SaveAsync(PayOsCredentialReferences.ApiKey, apiKey.Trim(), cancellationToken);
            await credentials.SaveAsync(PayOsCredentialReferences.ChecksumKey, checksumKey.Trim(), cancellationToken);
        }
        await settings.SetPaymentSettingsAsync(normalized);
        await audit.AppendAsync(new PaymentConfigurationAudit(
            Guid.NewGuid().ToString("N"), auth.User!.Id, auth.User.DisplayName, DateTimeOffset.Now,
            changesCredentials ? "PayOsCredentialsUpdated" : "PaymentSettingsUpdated",
            normalized.QrProvider, changesCredentials), cancellationToken);
    }

    public async Task DeletePayOsCredentialsAsync(string administratorPassword, CancellationToken cancellationToken = default)
    {
        EnsureAdministrator(administratorPassword);
        var current = await settings.GetPaymentSettingsAsync();
        await settings.SetPaymentSettingsAsync(current with
        {
            QrEnabled = false,
            SplitCashQrEnabled = false,
            QrProvider = "PayOS",
            QrMerchantAccount = "",
            ProviderApiTokenReference = "",
            ProviderMerchantAccountReference = "",
            ProviderBankCode = "",
            ProviderWebhookSecretReference = ""
        });
        await credentials.DeleteAsync(PayOsCredentialReferences.ApiKey, cancellationToken);
        await credentials.DeleteAsync(PayOsCredentialReferences.ChecksumKey, cancellationToken);
        await audit.AppendAsync(new PaymentConfigurationAudit(
            Guid.NewGuid().ToString("N"), auth.User!.Id, auth.User.DisplayName, DateTimeOffset.Now,
            "PayOsCredentialsDeleted", "PayOS", true), cancellationToken);
    }

    private void EnsureAdministrator(string password)
    {
        if (auth.User?.Role != UserRole.Administrator)
            throw new UnauthorizedAccessException("Chỉ quản trị viên hệ thống được thay đổi cấu hình thanh toán.");
        if (!auth.VerifyCurrentPassword(password))
            throw new UnauthorizedAccessException("Mật khẩu quản trị viên không đúng.");
    }
}

public interface IPaymentProviderRegistry
{
    IPaymentProvider? ResolveQr(PaymentSettings settings);
    IPaymentProvider? ResolveEdc(PaymentSettings settings);
    IPaymentProviderTransactionSource? ResolveReconciliation(PaymentSettings settings) => null;
}

public sealed class LocalPaymentProviderRegistry(
    Func<PaymentSettings, IPaymentProvider?>? qrFactory = null,
    Func<PaymentSettings, IPaymentProviderTransactionSource?>? reconciliationFactory = null) : IPaymentProviderRegistry
{
    public IPaymentProvider? ResolveQr(PaymentSettings settings) =>
        settings.QrEnabled && string.Equals(settings.QrProvider, "PayOS", StringComparison.OrdinalIgnoreCase)
            ? qrFactory?.Invoke(settings)
            : null;

    // An integrated EDC must be supplied by a deployment-specific adapter. Never fall back to manual success silently.
    public IPaymentProvider? ResolveEdc(PaymentSettings settings) => null;
    public IPaymentProviderTransactionSource? ResolveReconciliation(PaymentSettings settings) => reconciliationFactory?.Invoke(settings);
}

public enum CashDrawerReason { Payment, Manual, Test }
public sealed record CashDrawerResult(bool Success, string Code = "", string Message = "");
public sealed record CashDrawerEvent(string Id, CashDrawerReason Reason, string OrderCode, string ActorId,
    string WorkSessionId, DateTimeOffset OccurredAt, bool Success, string ResultCode, string ResultMessage);
public interface ICashDrawerEventStore
{
    Task AppendAsync(CashDrawerEvent drawerEvent, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CashDrawerEvent>> ForWorkSessionAsync(string workSessionId, CancellationToken cancellationToken = default);
}
public interface ICashDrawer
{
    Task<CashDrawerResult> OpenAsync(string orderCode, string actorId, string workSessionId, CashDrawerReason reason, CancellationToken cancellationToken = default);
}

public sealed class AuditedCashDrawer(ICashDrawer inner, ICashDrawerEventStore events, Func<DateTimeOffset>? now = null) : ICashDrawer
{
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.Now);

    public async Task<CashDrawerResult> OpenAsync(string orderCode, string actorId, string workSessionId, CashDrawerReason reason, CancellationToken cancellationToken = default)
    {
        CashDrawerResult result;
        try
        {
            result = await inner.OpenAsync(orderCode, actorId, workSessionId, reason, cancellationToken);
        }
        catch (Exception ex)
        {
            try
            {
                await RecordAsync(false, ex is UnauthorizedAccessException ? "UNAUTHORIZED" : "ERROR",
                    ex is UnauthorizedAccessException ? "Không được phép mở két." : "Adapter két tiền gặp lỗi.", cancellationToken);
            }
            catch { /* Preserve the original authorization/device failure. */ }
            throw;
        }

        try
        {
            await RecordAsync(result.Success, result.Code, result.Message, cancellationToken);
            return result;
        }
        catch (Exception ex)
        {
            return new CashDrawerResult(false, "AUDIT_FAILED",
                $"Két có thể đã nhận lệnh nhưng không ghi được audit: {Sanitize(ex.Message)}");
        }

        Task RecordAsync(bool success, string code, string message, CancellationToken token) =>
            events.AppendAsync(new CashDrawerEvent(Guid.NewGuid().ToString("N"), reason, orderCode.Trim(), actorId,
                workSessionId, _now(), success, code.Trim(), Sanitize(message)), token);
    }

    private static string Sanitize(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return "";
        var clean = message.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean[..Math.Min(clean.Length, 300)];
    }
}

public sealed class DisabledCashDrawer : ICashDrawer
{
    public Task<CashDrawerResult> OpenAsync(string orderCode, string actorId, string workSessionId, CashDrawerReason reason, CancellationToken cancellationToken = default) =>
        Task.FromResult(new CashDrawerResult(false, "NOT_CONFIGURED", "Két tiền chưa được cấu hình."));
}

public sealed class AuthorizedCashDrawer(ICashDrawer inner, AuthSession auth) : ICashDrawer
{
    public Task<CashDrawerResult> OpenAsync(string orderCode, string actorId, string workSessionId, CashDrawerReason reason, CancellationToken cancellationToken = default)
    {
        if (auth.User?.Id != actorId || auth.WorkSession?.Id != workSessionId)
            throw new UnauthorizedAccessException("Không được mở két cho người dùng hoặc ca làm việc khác.");
        var permitted = reason == CashDrawerReason.Payment ? auth.HasPermission(PosPermission.SalesCheckout)
            : reason == CashDrawerReason.Test ? auth.HasPermission(PosPermission.SettingsManage) || auth.HasPermission(PosPermission.SupportDiagnostics)
            : auth.HasPermission(PosPermission.CashDrawerOpen);
        if (!permitted) throw new UnauthorizedAccessException();
        return inner.OpenAsync(orderCode, actorId, workSessionId, reason, cancellationToken);
    }
}

public sealed record PaymentAttempt(
    string Id,
    string PaymentLineId,
    string IdempotencyKey,
    PaymentAttemptStatus Status,
    string Provider = "",
    string ProviderReference = "",
    string ProviderTransactionId = "",
    DateTimeOffset? ExpiresAt = null,
    DateTimeOffset? LastCheckedAt = null,
    string FailureCode = "",
    string FailureMessage = "",
    IReadOnlyDictionary<string, string>? SafeMetadata = null,
    PaymentVerificationLevel Verification = PaymentVerificationLevel.Unverified,
    DateTimeOffset? CreatedAt = null)
{
    public IReadOnlyDictionary<string, string> SafeMetadata { get; init; } = SafeMetadata ?? new Dictionary<string, string>();
}

public sealed record PaymentLine(
    string Id,
    PaymentMethod Method,
    decimal Amount,
    decimal Tendered,
    decimal Change,
    PaymentLineStatus Status,
    PaymentConfirmationSource ConfirmationSource,
    DateTimeOffset ConfirmedAt,
    string ConfirmedBy,
    string Provider = "",
    string Reference = "",
    IReadOnlyList<PaymentAttempt>? Attempts = null)
{
    public PaymentMethod Method { get; init; } = PaymentMethods.Normalize(Method);
    public IReadOnlyList<PaymentAttempt> Attempts { get; init; } = Attempts ?? [];
    public bool IsCash => Method == PaymentMethod.Cash;
}

public sealed record PaymentSession(
    string Id,
    string OrderCode,
    decimal Total,
    PaymentSessionStatus Status,
    IReadOnlyList<PaymentLine> Lines,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string CashierId,
    string CashierName,
    string WorkSessionId,
    int Version = 1,
    string SnapshotKey = "")
{
    public decimal PaidAmount => Lines.Where(line => line.Status == PaymentLineStatus.Succeeded).Sum(line => line.Amount);
    public decimal Remaining => Math.Max(Total - PaidAmount, 0m);

    public static PaymentSession Create(string orderCode, decimal total, UserAccount cashier, WorkSession workSession, DateTimeOffset? now = null, string snapshotKey = "") =>
        Create(orderCode, total, cashier.Id, cashier.DisplayName, workSession.Id, now, snapshotKey);

    public static PaymentSession Create(string orderCode, decimal total, string cashierId, string cashierName, string workSessionId, DateTimeOffset? now = null, string snapshotKey = "")
    {
        PaymentRules.RequireVnd(total, nameof(total), positive: true);
        if (string.IsNullOrWhiteSpace(orderCode)) throw new ArgumentException("Mã đơn không được để trống.", nameof(orderCode));
        if (string.IsNullOrWhiteSpace(cashierId) || string.IsNullOrWhiteSpace(workSessionId))
            throw new ArgumentException("Phiên thanh toán phải gắn với thu ngân và ca làm việc.");
        var createdAt = now ?? DateTimeOffset.Now;
        return new(Guid.NewGuid().ToString("N"), orderCode, total, PaymentSessionStatus.AwaitingPayment, [],
            createdAt, createdAt, cashierId, cashierName, workSessionId, SnapshotKey: snapshotKey);
    }

    public PaymentSession AddSucceededCash(decimal amount, decimal tendered, DateTimeOffset now)
    {
        PaymentRules.RequireAllocation(amount, Remaining);
        PaymentRules.RequireVnd(tendered, nameof(tendered));
        if (tendered < amount) throw new InvalidOperationException("Tiền khách đưa không đủ cho phần tiền mặt.");
        var line = new PaymentLine(Guid.NewGuid().ToString("N"), PaymentMethod.Cash, amount, tendered,
            tendered - amount, PaymentLineStatus.Succeeded, PaymentConfirmationSource.Cash,
            now, CashierId);
        return AddLine(line, now);
    }

    public PaymentSession AddSucceededManual(PaymentMethod method, decimal amount, string reference, DateTimeOffset now)
    {
        if (method != PaymentMethod.Card)
            throw new ArgumentOutOfRangeException(nameof(method), "Chỉ thanh toán thẻ qua EDC độc lập được xác nhận thủ công.");
        PaymentRules.RequireAllocation(amount, Remaining);
        var cleanReference = reference.Trim();
        if (string.IsNullOrWhiteSpace(cleanReference))
            throw new InvalidOperationException("Vui lòng nhập mã tham chiếu giao dịch.");

        var lineId = Guid.NewGuid().ToString("N");
        var attempt = new PaymentAttempt(Guid.NewGuid().ToString("N"), lineId,
            $"{Id}:{lineId}", PaymentAttemptStatus.Succeeded, Provider: "Thiết bị độc lập",
            ProviderReference: cleanReference, LastCheckedAt: now, CreatedAt: now);
        var line = new PaymentLine(lineId, method, amount, 0m, 0m, PaymentLineStatus.Succeeded,
            PaymentConfirmationSource.Manual, now, CashierId, "Thiết bị độc lập", cleanReference, [attempt]);
        return AddLine(line, now);
    }

    public PaymentSession AddSucceededDeposit(string reservationId, decimal amount, DateTimeOffset now)
    {
        PaymentRules.RequireAllocation(amount, Remaining);
        var id = reservationId.Trim();
        if (id.Length == 0) throw new InvalidOperationException("Khoản tiền cọc phải gắn với booking.");
        if (Lines.Any(line => line.Method == PaymentMethod.DepositCredit && line.Reference == id))
            throw new InvalidOperationException("Tiền cọc của booking đã được thêm vào phiên thanh toán.");
        return AddLine(new PaymentLine(Guid.NewGuid().ToString("N"), PaymentMethod.DepositCredit, amount, 0m, 0m,
            PaymentLineStatus.Succeeded, PaymentConfirmationSource.Manual, now, CashierId,
            "ReservationDeposit", id), now);
    }

    public PaymentSession AddPendingProvider(PaymentMethod method, decimal amount, string provider,
        string providerReference, string idempotencyKey, DateTimeOffset now, DateTimeOffset? expiresAt = null,
        string qrPayload = "", IReadOnlyDictionary<string, string>? safeMetadata = null)
    {
        if (method is PaymentMethod.Cash or PaymentMethod.Combined or PaymentMethod.DepositCredit)
            throw new ArgumentOutOfRangeException(nameof(method));
        if (Lines.SelectMany(line => line.Attempts).Any(attempt => attempt.Status is PaymentAttemptStatus.Created or PaymentAttemptStatus.Pending or PaymentAttemptStatus.Unknown))
            throw new InvalidOperationException("Giao dịch trước đang chờ hoặc chưa rõ trạng thái; phải kiểm tra/giải quyết trước khi tạo lại.");
        PaymentRules.RequireAllocation(amount, Remaining);
        if (string.IsNullOrWhiteSpace(provider) || string.IsNullOrWhiteSpace(providerReference) || string.IsNullOrWhiteSpace(idempotencyKey))
            throw new InvalidOperationException("Provider, tham chiếu và idempotency key là bắt buộc.");
        if (Lines.SelectMany(line => line.Attempts).Any(attempt => attempt.IdempotencyKey == idempotencyKey))
            throw new InvalidOperationException("Idempotency key đã tồn tại trong phiên thanh toán.");

        var lineId = Guid.NewGuid().ToString("N");
        var metadata = new Dictionary<string, string>(safeMetadata ?? new Dictionary<string, string>());
        if (!string.IsNullOrWhiteSpace(qrPayload)) metadata["qrPayload"] = qrPayload;
        var attempt = new PaymentAttempt(Guid.NewGuid().ToString("N"), lineId, idempotencyKey,
            PaymentAttemptStatus.Pending, provider.Trim(), providerReference.Trim(), ExpiresAt: expiresAt, LastCheckedAt: now,
            SafeMetadata: metadata, CreatedAt: now);
        var line = new PaymentLine(lineId, method, amount, 0m, 0m, PaymentLineStatus.Pending,
            PaymentConfirmationSource.Provider, now, "", provider.Trim(), providerReference.Trim(), [attempt]);
        return AddLine(line, now);
    }

    public PaymentSession ConfirmAttemptManually(string attemptId, string reference, DateTimeOffset now)
    {
        var cleanReference = reference.Trim();
        if (string.IsNullOrWhiteSpace(cleanReference))
            throw new InvalidOperationException("Vui lòng nhập mã tham chiếu giao dịch.");
        var line = Lines.FirstOrDefault(item => item.Attempts.Any(attempt => attempt.Id == attemptId))
            ?? throw new InvalidOperationException("Không tìm thấy payment attempt.");
        var attempt = line.Attempts.Single(item => item.Id == attemptId);
        if (line.Method == PaymentMethod.QrTransfer)
            throw new InvalidOperationException("QR PayOS chỉ được xác nhận bằng kết quả đã xác minh từ provider.");
        if (attempt.Status is PaymentAttemptStatus.Succeeded or PaymentAttemptStatus.Failed or PaymentAttemptStatus.Cancelled or PaymentAttemptStatus.Expired)
            throw new InvalidOperationException("Không được xác nhận thủ công attempt đã ở trạng thái cuối.");
        var updatedAttempt = attempt with
        {
            Status = PaymentAttemptStatus.Succeeded,
            ProviderTransactionId = cleanReference,
            LastCheckedAt = now
        };
        var updatedLine = line with
        {
            Status = PaymentLineStatus.Succeeded,
            ConfirmationSource = PaymentConfirmationSource.Manual,
            ConfirmedAt = now,
            ConfirmedBy = CashierId,
            Reference = cleanReference,
            Attempts = line.Attempts.Select(item => item.Id == attemptId ? updatedAttempt : item).ToList()
        };
        var lines = Lines.Select(item => item.Id == line.Id ? updatedLine : item).ToList();
        var paid = lines.Where(item => item.Status == PaymentLineStatus.Succeeded).Sum(item => item.Amount);
        if (paid > Total) throw new InvalidOperationException("Tổng thanh toán không được vượt tổng đơn.");
        var status = paid == Total ? PaymentSessionStatus.Paid : paid > 0m ? PaymentSessionStatus.PartiallyPaid : PaymentSessionStatus.AwaitingPayment;
        return this with { Lines = lines, Status = status, UpdatedAt = now, Version = Version + 1 };
    }

    public PaymentSession RecoverAfterInterruption(DateTimeOffset now)
    {
        var changed = false;
        var lines = Lines.Select(line =>
        {
            var attempts = line.Attempts.Select(attempt =>
            {
                if (attempt.Status is not (PaymentAttemptStatus.Created or PaymentAttemptStatus.Pending)) return attempt;
                changed = true;
                return attempt with { Status = PaymentAttemptStatus.Unknown, LastCheckedAt = now, FailureMessage = "Ứng dụng bị gián đoạn; phải kiểm tra provider trước khi thử lại." };
            }).ToList();
            return changed && line.Status == PaymentLineStatus.Pending
                ? line with { Status = PaymentLineStatus.Unknown, Attempts = attempts }
                : line with { Attempts = attempts };
        }).ToList();
        return changed ? this with { Lines = lines, UpdatedAt = now, Version = Version + 1 } : this;
    }

    // Resolve a durable PayOS creation intent after a lost POST response. The order code
    // can be queried at PayOS; bind its verified paymentLinkId before applying status.
    public PaymentSession BindProviderReference(string attemptId, string reference, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reference)) throw new ArgumentException("Thiếu tham chiếu PayOS.", nameof(reference));
        var line = Lines.Single(item => item.Attempts.Any(a => a.Id == attemptId));
        var attempt = line.Attempts.Single(a => a.Id == attemptId);
        if (attempt.SafeMetadata.GetValueOrDefault("creationIntent") != "payos-order-code")
            throw new InvalidOperationException("Không phải ý định tạo PayOS đang chờ.");
        if (attempt.Status is not (PaymentAttemptStatus.Pending or PaymentAttemptStatus.Unknown))
            throw new InvalidOperationException("Không thể đổi tham chiếu của giao dịch đã kết thúc.");
        var updated = line with { Reference = reference, Attempts = line.Attempts.Select(a => a.Id == attemptId
            ? a with { ProviderReference = reference, SafeMetadata = new Dictionary<string, string>(a.SafeMetadata.Where(p => p.Key != "creationIntent")) }
            : a).ToList() };
        return this with { Lines = Lines.Select(l => l.Id == line.Id ? updated : l).ToList(), UpdatedAt = now, Version = Version + 1 };
    }

    public PaymentSession ApplyProviderResult(string attemptId, PaymentProviderResult result, DateTimeOffset now)
    {
        var line = Lines.FirstOrDefault(item => item.Attempts.Any(attempt => attempt.Id == attemptId))
            ?? throw new InvalidOperationException("Không tìm thấy payment attempt.");
        var attempt = line.Attempts.Single(item => item.Id == attemptId);
        if (attempt.Status is PaymentAttemptStatus.Succeeded or PaymentAttemptStatus.Failed or PaymentAttemptStatus.Cancelled or PaymentAttemptStatus.Expired)
        {
            if (attempt.Status == result.Status && (string.IsNullOrWhiteSpace(result.ProviderTransactionId)
                || attempt.ProviderTransactionId == result.ProviderTransactionId)) return this;
            throw new InvalidOperationException("Không được thay đổi trạng thái cuối của payment attempt.");
        }
        if (result.Status == PaymentAttemptStatus.Created)
            throw new InvalidOperationException("Provider không được đưa attempt trở lại trạng thái Created.");
        if (!string.IsNullOrWhiteSpace(result.ProviderReference) && result.ProviderReference != attempt.ProviderReference)
            throw new InvalidOperationException("Tham chiếu provider không khớp payment attempt.");
        if (result.Status == PaymentAttemptStatus.Succeeded && result.Verification == PaymentVerificationLevel.Unverified)
            throw new InvalidOperationException("Provider chưa cung cấp bằng chứng xác minh giao dịch.");
        if (result.Status == PaymentAttemptStatus.Succeeded && !result.Amount.HasValue)
            throw new InvalidOperationException("Provider chưa trả về số tiền để đối chiếu.");
        if (result.Amount.HasValue && result.Amount.Value != line.Amount)
            throw new InvalidOperationException("Số tiền provider trả về không khớp khoản thanh toán.");
        if (result.Status == PaymentAttemptStatus.Succeeded && string.IsNullOrWhiteSpace(result.ProviderTransactionId))
            throw new InvalidOperationException("Provider chưa trả về mã giao dịch duy nhất.");
        if (!string.Equals(result.Currency, "VND", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Đơn vị tiền provider trả về không hợp lệ.");
        if (!string.IsNullOrWhiteSpace(result.ProviderTransactionId)
            && Lines.SelectMany(item => item.Attempts).Any(item => item.Id != attemptId && item.ProviderTransactionId == result.ProviderTransactionId))
            throw new InvalidOperationException("Mã giao dịch provider đã được dùng.");

        var updatedAttempt = attempt with
        {
            Status = result.Status,
            ProviderTransactionId = result.ProviderTransactionId,
            ExpiresAt = result.ExpiresAt ?? attempt.ExpiresAt,
            LastCheckedAt = now,
            FailureCode = result.FailureCode,
            FailureMessage = result.FailureMessage,
            SafeMetadata = result.SafeMetadata.Count == 0 ? attempt.SafeMetadata : result.SafeMetadata,
            Verification = result.Verification
        };
        var lineStatus = result.Status switch
        {
            PaymentAttemptStatus.Succeeded => PaymentLineStatus.Succeeded,
            PaymentAttemptStatus.Failed => PaymentLineStatus.Failed,
            PaymentAttemptStatus.Cancelled => PaymentLineStatus.Cancelled,
            PaymentAttemptStatus.Expired => PaymentLineStatus.Expired,
            PaymentAttemptStatus.Unknown => PaymentLineStatus.Unknown,
            _ => PaymentLineStatus.Pending
        };
        var updatedLine = line with
        {
            Status = lineStatus,
            ConfirmedAt = result.Status == PaymentAttemptStatus.Succeeded ? now : line.ConfirmedAt,
            ConfirmedBy = result.Status == PaymentAttemptStatus.Succeeded ? line.Provider : line.ConfirmedBy,
            Attempts = line.Attempts.Select(item => item.Id == attemptId ? updatedAttempt : item).ToList()
        };
        var lines = Lines.Select(item => item.Id == line.Id ? updatedLine : item).ToList();
        var paid = lines.Where(item => item.Status == PaymentLineStatus.Succeeded).Sum(item => item.Amount);
        if (paid > Total) throw new InvalidOperationException("Tổng thanh toán không được vượt tổng đơn.");
        var status = paid == Total ? PaymentSessionStatus.Paid : paid > 0m ? PaymentSessionStatus.PartiallyPaid : PaymentSessionStatus.AwaitingPayment;
        return this with { Lines = lines, Status = status, UpdatedAt = now, Version = Version + 1 };
    }

    private PaymentSession AddLine(PaymentLine line, DateTimeOffset now)
    {
        if (Status == PaymentSessionStatus.Paid) throw new InvalidOperationException("Phiên thanh toán đã hoàn tất.");
        var lines = Lines.Append(line).ToList();
        var paid = lines.Where(item => item.Status == PaymentLineStatus.Succeeded).Sum(item => item.Amount);
        if (paid > Total) throw new InvalidOperationException("Tổng thanh toán không được vượt tổng đơn.");
        var status = paid == Total ? PaymentSessionStatus.Paid : paid > 0m ? PaymentSessionStatus.PartiallyPaid : PaymentSessionStatus.AwaitingPayment;
        return this with { Lines = lines, Status = status, UpdatedAt = now, Version = Version + 1 };
    }

    public void EnsurePayableBy(UserAccount? cashier, WorkSession? workSession)
    {
        if (cashier is null || workSession is null || cashier.Id != CashierId || workSession.Id != WorkSessionId)
            throw new UnauthorizedAccessException("Phiên thanh toán không thuộc ca làm việc hiện tại.");
        if (workSession.Status != WorkSessionStatus.Open)
            throw new InvalidOperationException("Ca đã kết, vui lòng mở ca mới trước khi thanh toán.");
        if (Status != PaymentSessionStatus.Paid || PaidAmount != Total)
            throw new InvalidOperationException("Tổng các khoản thành công chưa bằng tổng đơn.");
        var succeeded = Lines.Where(line => line.Status == PaymentLineStatus.Succeeded).ToArray();
        if (succeeded.Length is < 1 or > 2)
            throw new InvalidOperationException("Phiên bản hiện tại chỉ hỗ trợ tối đa hai khoản thanh toán thành công.");
        if (succeeded.Length == 2)
        {
            var depositCount = succeeded.Count(x => x.Method == PaymentMethod.DepositCredit);
            var validDepositPair = depositCount == 1 && succeeded.Any(x => x.Method is PaymentMethod.Cash or PaymentMethod.Card or PaymentMethod.QrTransfer);
            var validCashQrPair = depositCount == 0 && succeeded.Any(x => x.Method == PaymentMethod.Cash) && succeeded.Any(x => x.Method == PaymentMethod.QrTransfer);
            if (!validDepositPair && !validCashQrPair)
                throw new InvalidOperationException("Chỉ hỗ trợ một khoản tiền cọc kết hợp một phương thức khác, hoặc kết hợp tiền mặt và QR.");
        }
    }
}

public static class PaymentRules
{
    public static void RequireVnd(decimal amount, string name, bool positive = false)
    {
        if (amount < 0m || decimal.Truncate(amount) != amount || (positive && amount == 0m))
            throw new ArgumentOutOfRangeException(name, "Số tiền VND phải là số nguyên không âm.");
    }

    public static void RequireAllocation(decimal amount, decimal remaining)
    {
        RequireVnd(amount, nameof(amount), positive: true);
        if (amount > remaining) throw new InvalidOperationException("Khoản thanh toán không được vượt số tiền còn lại.");
    }
}

public static class Payment
{
    public static readonly decimal[] Notes =
        [10_000m, 20_000m, 50_000m, 100_000m, 200_000m, 500_000m];

    public static decimal ChangeDue(decimal tendered, decimal total) =>
        tendered <= total ? 0m : tendered - total;

    public static bool IsSettled(decimal tendered, decimal total) => tendered >= total;

    public static IReadOnlyList<decimal> SuggestTendered(decimal total, int count = 4)
    {
        if (total <= 0) return [];
        var suggestions = new List<decimal> { total };
        foreach (var note in Notes)
        {
            var rounded = Math.Ceiling(total / note) * note;
            if (rounded > total && !suggestions.Contains(rounded)) suggestions.Add(rounded);
        }
        suggestions.Sort();
        return suggestions.Take(count).ToList();
    }

    public static string Label(PaymentMethod method) => method switch
    {
        PaymentMethod.Card => "Thẻ",
        PaymentMethod.QrTransfer => "Chuyển khoản QR",
        PaymentMethod.Combined => "Kết hợp",
        PaymentMethod.DepositCredit => "Tiền cọc booking",
        PaymentMethod.ExternalOnline => "Thanh toán online",
        _ => "Tiền mặt"
    };

    public static string Summary(IReadOnlyList<PaymentLine> lines, PaymentMethod fallback) =>
        lines.Count > 1 ? "Kết hợp" : lines.Count == 1 ? Label(lines[0].Method) : Label(fallback);
}
