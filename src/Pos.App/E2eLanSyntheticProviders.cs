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
    internal static IPaymentProvider Qr() => new SyntheticProvider("PayOS");

    /// <summary>Reports a terminal key; the Server accepts any configured terminal adapter.</summary>
    internal static IPaymentProvider Edc() => new SyntheticProvider("EdcTerminal");

    private sealed class SyntheticProvider(string key) : IPaymentProvider
    {
        public string Key => key;

        private bool IsTransfer => string.Equals(key, "PayOS", StringComparison.OrdinalIgnoreCase);

        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request,
            CancellationToken cancellationToken = default) =>
            // A transfer provider answers Pending - the customer has not scanned yet - while a terminal answers the
            // charge immediately, which is what the two real adapters do.
            Task.FromResult(new PaymentProviderResult(
                IsTransfer ? PaymentAttemptStatus.Pending : PaymentAttemptStatus.Succeeded,
                $"{key}-REF-1", $"{key}-TXN-1", "0002010102122610...synthetic", DateTimeOffset.Now.AddMinutes(15),
                Amount: IsTransfer ? null : request.Amount,
                Verification: IsTransfer ? PaymentVerificationLevel.Unverified : PaymentVerificationLevel.ProviderApi));

        public Task<PaymentProviderResult> GetStatusAsync(string providerReference,
            CancellationToken cancellationToken = default) =>
            // Asked again, the synthetic transfer provider reports the money arrived, with the evidence the domain needs.
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Succeeded, providerReference,
                $"{key}-TXN-1", "0002010102122610...synthetic", null,
                Verification: PaymentVerificationLevel.ProviderApi));

        public Task<PaymentProviderResult> CancelAsync(string providerReference,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Cancelled, providerReference));
    }
}
#endif
