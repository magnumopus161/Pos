#if DEBUG
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Core;

namespace Pos.App;

internal sealed record E2eSePayRecord(string Reference, decimal Amount, DateTimeOffset CreatedAt);

internal sealed class E2eSePayPaymentProvider(string dataDirectory, string scenario) : IPaymentProvider, IPaymentProviderTransactionSource
{
    private readonly string _path = Path.Combine(dataDirectory, "e2e-sepay.json");
    private readonly SemaphoreSlim _gate = new(1, 1);
    public string Key => "SePay";

    public async Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
    {
        PaymentRules.RequireVnd(request.Amount, nameof(request.Amount), positive: true);
        var reference = "POSE2E" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.IdempotencyKey)))[..18];
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var rows = await ReadAsync(cancellationToken);
            if (rows.All(x => x.Reference != reference))
            {
                rows.Add(new(reference, request.Amount, DateTimeOffset.Now));
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                await File.WriteAllTextAsync(_path, JsonSerializer.Serialize(rows), cancellationToken);
            }
        }
        finally { _gate.Release(); }
        return new(PaymentAttemptStatus.Pending, reference, QrPayload: $"E2E-QR|REF={reference}|AMT={request.Amount:0}",
            ExpiresAt: DateTimeOffset.Now.AddMinutes(5), Amount: request.Amount,
            SafeMetadata: new Dictionary<string, string> { ["mode"] = "e2e-sepay" });
    }

    public async Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default)
    {
        var row = (await ReadAsync(cancellationToken)).SingleOrDefault(x => x.Reference == providerReference);
        if (row is null || scenario.Equals("missing", StringComparison.OrdinalIgnoreCase))
            return new(PaymentAttemptStatus.Pending, providerReference, FailureCode: "NOT_RECEIVED", FailureMessage: "SePay E2E chưa ghi nhận giao dịch.");
        if (scenario.Equals("unavailable", StringComparison.OrdinalIgnoreCase))
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "PROVIDER_UNAVAILABLE", FailureMessage: "SePay E2E tạm thời không khả dụng.");
        var amount = scenario.Equals("mismatch", StringComparison.OrdinalIgnoreCase) ? row.Amount + 1_000m : row.Amount;
        return new(PaymentAttemptStatus.Succeeded, providerReference, TransactionId(providerReference), Amount: amount,
            Verification: PaymentVerificationLevel.ProviderApi,
            SafeMetadata: new Dictionary<string, string> { ["verification"] = "ProviderApi", ["mode"] = "e2e-sepay" });
    }

    public Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default) =>
        Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "CANCEL_NOT_SUPPORTED"));

    public async Task<IReadOnlyList<ProviderTransactionEvidence>> TransactionsAsync(DateOnly businessDate, CancellationToken cancellationToken = default)
    {
        var rows = (await ReadAsync(cancellationToken)).Where(x => DateOnly.FromDateTime(x.CreatedAt.LocalDateTime) == businessDate).ToArray();
        if (scenario.Equals("missing", StringComparison.OrdinalIgnoreCase) || scenario.Equals("unavailable", StringComparison.OrdinalIgnoreCase)) return [];
        return rows.SelectMany(row =>
        {
            var amount = scenario.Equals("mismatch", StringComparison.OrdinalIgnoreCase) ? row.Amount + 1_000m : row.Amount;
            var first = Evidence(row, amount, TransactionId(row.Reference));
            return scenario.Equals("duplicate", StringComparison.OrdinalIgnoreCase)
                ? new[] { first, Evidence(row, amount, TransactionId(row.Reference) + "-2") }
                : new[] { first };
        }).ToArray();
    }

    public ProviderTransactionEvidence VerifyAndParseCallback(PaymentWebhookEnvelope envelope) => throw new NotSupportedException("E2E adapter does not expose callbacks.");

    private ProviderTransactionEvidence Evidence(E2eSePayRecord row, decimal amount, string id) =>
        new(Key, id, row.CreatedAt, amount, "VND", "in", row.Reference, "e2e-account", new Dictionary<string, string> { ["mode"] = "e2e-sepay" });
    private static string TransactionId(string reference) => "E2E-TX-" + reference[^8..];
    private async Task<List<E2eSePayRecord>> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path)) return [];
        return JsonSerializer.Deserialize<List<E2eSePayRecord>>(await File.ReadAllTextAsync(_path, cancellationToken)) ?? [];
    }
}
#endif
