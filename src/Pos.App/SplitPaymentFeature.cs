namespace Pos.App;

/// <summary>Opt-in deployment gate for new cash + PayOS QR checkouts; existing payment sessions remain recoverable.</summary>
public static class SplitPaymentFeature
{
    public const string EnvironmentVariable = "POS_SPLIT_CASH_QR_ENABLED";
    public static bool Enabled => string.Equals(Environment.GetEnvironmentVariable(EnvironmentVariable), "1", StringComparison.Ordinal);
}
