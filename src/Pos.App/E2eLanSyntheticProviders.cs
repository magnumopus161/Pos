#if DEBUG
using Pos.Core;

namespace Pos.App;

/// <summary>
/// Explicit disposable E2E bootstrap: mounts SYNTHETIC payment adapters so the native two-device suites can drive the
/// QR, split and integrated-EDC paths without a real PayOS merchant or a physical terminal. The whole seam is absent
/// from Release binaries, and it only activates for an E2E launch that asks for it - never on a normal Debug launch.
/// </summary>
internal static class E2eLanSyntheticProviders
{
    internal static bool IsEnabled(IEnumerable<string> arguments)
    {
        var args = arguments.ToArray();
        // One explicit flag is enough: this seam is DEBUG-only and never active without it. Requiring --e2e-bootstrap as
        // well coupled it to an unrelated bootstrap switch and made this Server behave differently from a normal one.
        return args.Contains("--e2e-lan-synthetic-providers", StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Reports the PayOS key, because the Server refuses a QR adapter that is not PayOS.</summary>
    private static readonly IPaymentProvider QrProvider = new SyntheticProvider("PayOS");
    private static readonly IPaymentProvider EdcProvider = new SyntheticProvider("EdcTerminal");
    internal static IPaymentProvider Qr() => QrProvider;

    /// <summary>Reports a terminal key; the Server accepts any configured terminal adapter.</summary>
    internal static IPaymentProvider Edc() => EdcProvider;

    private sealed class SyntheticProvider(string key) : IPaymentProvider
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, decimal> _amounts = new();
        public string Key => key;

        private bool IsTransfer => string.Equals(key, "PayOS", StringComparison.OrdinalIgnoreCase);

        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reference = $"{key}-{Guid.NewGuid():N}";
            _amounts[reference] = request.Amount;
            // A transfer answers Pending; a terminal reports its charge immediately. Each operation has its own
            // reference/amount, so simultaneous bills cannot accidentally fund one another in the disposable fixture.
            return Task.FromResult(new PaymentProviderResult(
                IsTransfer ? PaymentAttemptStatus.Pending : PaymentAttemptStatus.Succeeded,
                reference, IsTransfer ? "" : reference + "-TXN", "0002010102122610...synthetic", DateTimeOffset.Now.AddMinutes(15),
                Amount: IsTransfer ? null : request.Amount,
                Verification: IsTransfer ? PaymentVerificationLevel.Unverified : PaymentVerificationLevel.ProviderApi));
        }

        public Task<PaymentProviderResult> GetStatusAsync(string providerReference,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_amounts.TryGetValue(providerReference, out var amount))
                return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, providerReference));
            // A verified answer must carry the exact amount for this line, not just a success flag.
            return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Succeeded, providerReference,
                providerReference + "-TXN", "0002010102122610...synthetic", null, Amount: amount,
                Verification: PaymentVerificationLevel.ProviderApi));
        }

        public Task<PaymentProviderResult> CancelAsync(string providerReference,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Cancelled, providerReference));
    }
}
#endif
