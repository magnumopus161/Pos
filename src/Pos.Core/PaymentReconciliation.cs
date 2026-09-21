namespace Pos.Core;

public enum PaymentReconciliationStatus
{
    Matched,
    Missing,
    AmountMismatch,
    Duplicate,
    Unexpected
}

public enum PaymentReconciliationResolution
{
    None,
    Investigated,
    AcceptedException
}

public sealed record ProviderTransactionEvidence(
    string Provider,
    string TransactionId,
    DateTimeOffset OccurredAt,
    decimal Amount,
    string Currency,
    string Direction,
    string ReferenceToken,
    string AccountId,
    IReadOnlyDictionary<string, string>? SafeMetadata = null)
{
    public IReadOnlyDictionary<string, string> SafeMetadata { get; init; } = SafeMetadata ?? new Dictionary<string, string>();
}

public sealed record PaymentReconciliationEntry(
    string Id,
    string RunId,
    DateOnly BusinessDate,
    string Provider,
    PaymentReconciliationStatus Status,
    string OrderCode,
    string PaymentSessionId,
    string PaymentAttemptId,
    string ProviderReference,
    decimal ExpectedAmount,
    decimal ProviderAmount,
    IReadOnlyList<string> ProviderTransactionIds,
    DateTimeOffset CreatedAt,
    PaymentReconciliationResolution Resolution = PaymentReconciliationResolution.None,
    string ResolutionReason = "",
    string ResolvedBy = "",
    DateTimeOffset? ResolvedAt = null);

public sealed record PaymentReconciliationSummary(
    string RunId,
    DateOnly BusinessDate,
    string Provider,
    DateTimeOffset CreatedAt,
    IReadOnlyList<PaymentReconciliationEntry> Entries)
{
    public int MatchedCount => Entries.Count(x => x.Status == PaymentReconciliationStatus.Matched);
    public int DiscrepancyCount => Entries.Count(x => x.Status != PaymentReconciliationStatus.Matched);
    public decimal ExpectedTotal => Entries.Where(x => x.PaymentAttemptId.Length > 0).Sum(x => x.ExpectedAmount);
    public decimal ProviderTotal => Entries.Sum(x => x.ProviderAmount);
}

public sealed record PaymentWebhookEnvelope(
    string Provider,
    long Timestamp,
    string Signature,
    ReadOnlyMemory<byte> RawBody);

public interface IPaymentProviderTransactionSource
{
    string Key { get; }
    Task<IReadOnlyList<ProviderTransactionEvidence>> TransactionsAsync(DateOnly businessDate, CancellationToken cancellationToken = default);
    ProviderTransactionEvidence VerifyAndParseCallback(PaymentWebhookEnvelope envelope);
}

public interface IPaymentProviderReferenceTransactionSource
{
    Task<IReadOnlyList<ProviderTransactionEvidence>> TransactionsForReferencesAsync(
        DateOnly businessDate,
        IReadOnlyList<string> providerReferences,
        CancellationToken cancellationToken = default);
}

public interface IPaymentReconciliationStore
{
    Task<PaymentSession?> ApplyVerifiedProviderResultAsync(ProviderTransactionEvidence evidence,
        PaymentVerificationLevel verification, CancellationToken cancellationToken = default);
    Task<PaymentReconciliationSummary> ReconcileAsync(
        DateOnly businessDate,
        string provider,
        IReadOnlyList<ProviderTransactionEvidence> transactions,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> ExpectedProviderReferencesAsync(
        DateOnly businessDate,
        string provider,
        CancellationToken cancellationToken = default);
    Task<PaymentReconciliationSummary?> LatestAsync(DateOnly businessDate, string provider, CancellationToken cancellationToken = default);
    Task<PaymentReconciliationEntry> ResolveAsync(
        string entryId,
        PaymentReconciliationResolution resolution,
        string reason,
        string actorId,
        CancellationToken cancellationToken = default);
}

public interface IPaymentWebhookProcessor
{
    Task<PaymentSession?> ProcessAsync(PaymentWebhookEnvelope envelope, CancellationToken cancellationToken = default);
}

public sealed class PaymentWebhookProcessor(
    IPaymentReconciliationStore store,
    ISettingsStore settings,
    IPaymentProviderRegistry providers) : IPaymentWebhookProcessor
{
    public async Task<PaymentSession?> ProcessAsync(PaymentWebhookEnvelope envelope, CancellationToken cancellationToken = default)
    {
        var paymentSettings = await settings.GetPaymentSettingsAsync();
        var source = providers.ResolveReconciliation(paymentSettings)
            ?? throw new InvalidOperationException("Provider callback chưa được cấu hình.");
        if (!string.Equals(source.Key, envelope.Provider, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Callback provider không khớp cấu hình.");
        var evidence = source.VerifyAndParseCallback(envelope);
        if (!string.Equals(evidence.AccountId, paymentSettings.ProviderBankAccountId.Trim(), StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Callback không thuộc tài khoản đã cấu hình.");
        return await store.ApplyVerifiedProviderResultAsync(evidence, PaymentVerificationLevel.SignedWebhook, cancellationToken);
    }
}

public interface IPaymentReconciliationService
{
    Task<PaymentReconciliationSummary> RefreshAsync(DateOnly businessDate, CancellationToken cancellationToken = default);
    Task<PaymentReconciliationSummary?> LatestAsync(DateOnly businessDate, CancellationToken cancellationToken = default);
    Task<PaymentReconciliationEntry> ResolveAsync(string entryId, PaymentReconciliationResolution resolution, string reason, CancellationToken cancellationToken = default);
}

public sealed class PaymentReconciliationService(
    IPaymentReconciliationStore store,
    ISettingsStore settings,
    IPaymentProviderRegistry providers,
    AuthSession auth) : IPaymentReconciliationService
{
    public async Task<PaymentReconciliationSummary> RefreshAsync(DateOnly businessDate, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.PaymentReconciliationView);
        var paymentSettings = await settings.GetPaymentSettingsAsync();
        var source = providers.ResolveReconciliation(paymentSettings)
            ?? throw new InvalidOperationException("Provider đối soát chưa được cấu hình hoặc credential reference không khả dụng.");
        var transactions = source is IPaymentProviderReferenceTransactionSource referenceSource
            ? await referenceSource.TransactionsForReferencesAsync(
                businessDate,
                await store.ExpectedProviderReferencesAsync(businessDate, source.Key, cancellationToken),
                cancellationToken)
            : await source.TransactionsAsync(businessDate, cancellationToken);
        if (string.Equals(source.Key, "PayOS", StringComparison.OrdinalIgnoreCase)
            && transactions.Any(transaction => !string.Equals(transaction.AccountId, paymentSettings.ProviderBankAccountId.Trim(), StringComparison.Ordinal)))
            throw new InvalidOperationException("Provider trả bằng chứng từ tài khoản không khớp cấu hình.");
        return await store.ReconcileAsync(businessDate, source.Key, transactions, cancellationToken);
    }

    public async Task<PaymentReconciliationSummary?> LatestAsync(DateOnly businessDate, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.PaymentReconciliationView);
        var paymentSettings = await settings.GetPaymentSettingsAsync();
        var key = providers.ResolveReconciliation(paymentSettings)?.Key ?? paymentSettings.QrProvider.Trim();
        return string.IsNullOrWhiteSpace(key) ? null : await store.LatestAsync(businessDate, key, cancellationToken);
    }

    public Task<PaymentReconciliationEntry> ResolveAsync(string entryId, PaymentReconciliationResolution resolution, string reason, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.PaymentReconciliationResolve);
        if (resolution == PaymentReconciliationResolution.None)
            throw new InvalidOperationException("Phải chọn kết quả xử lý đối soát.");
        var actorId = auth.User?.Id ?? throw new UnauthorizedAccessException();
        return store.ResolveAsync(entryId, resolution, reason, actorId, cancellationToken);
    }

    private void Require(PosPermission permission)
    {
        if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException();
    }
}
