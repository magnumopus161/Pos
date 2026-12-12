namespace Pos.Portal.Web;

/// <summary>
/// Everything the licence website needs from its host. Read once from the environment so the same
/// build runs as a public shop on a real server and as an offline demo without code changes.
///
/// Nothing here is required to browse prices: a missing payment or signing secret only disables the
/// purchase step, so the marketing pages keep working while the operator finishes configuration.
/// </summary>
public sealed record PortalOptions
{
    public const string ManualProvider = "manual";
    public const string PayOsProvider = "payos";

    /// <summary>Absolute public address of this site, used for payment return/cancel urls.</summary>
    public string PublicBaseUrl { get; init; } = "";

    /// <summary>Folder holding the orders database. Defaults to %LOCALAPPDATA%\Pos.Portal.</summary>
    public string DataDirectory { get; init; } = "";

    /// <summary>Optional folder holding downloadable installer/update packages. Defaults to &lt;DataDirectory&gt;/releases.</summary>
    public string ReleasesDirectory { get; init; } = "";

    /// <summary><c>manual</c> (bank transfer confirmed by the operator) or <c>payos</c>.</summary>
    public string Provider { get; init; } = ManualProvider;

    public string PayOsClientId { get; init; } = "";
    public string PayOsApiKey { get; init; } = "";
    public string PayOsChecksumKey { get; init; } = "";

    /// <summary>PayOS API host. Only changed for local/sandbox verification.</summary>
    public string PayOsEndpoint { get; init; } = "";

    /// <summary>ECDSA P-256 private key PEM used to sign .bblicense files. Never committed.</summary>
    public string LicensePrivateKeyPem { get; init; } = "";

    /// <summary>Optional operator-supplied copy of the app's verifier key, used to self-check the pair.</summary>
    public string LicensePublicKeyPem { get; init; } = "";

    /// <summary>Secret that unlocks /admin. Compared in fixed time; also keys the admin form posts.</summary>
    public string AdminToken { get; init; } = "";

    /// <summary>Bank transfer instructions shown when no payment gateway is configured.</summary>
    public string BankTransferInfo { get; init; } = "";

    // Verified account registration is disabled unless a real TLS SMTP sender is configured.
    public bool SubscriptionPilotEnabled { get; init; }

    /// <summary>
    /// Plain-HTTP hosting (dev box, container behind a TLS terminator that keeps the scheme). The auth cookie
    /// loses the `__Host-` prefix and stops being `Secure`-only so sign-in works without HTTPS.
    /// </summary>
    public bool InsecureHttp { get; init; }
    public string SmtpHost { get; init; } = "";
    public int SmtpPort { get; init; } = 587;
    public string SmtpUser { get; init; } = "";
    public string SmtpPassword { get; init; } = "";
    public string SmtpFrom { get; init; } = "";
    public bool CanEmail => !string.IsNullOrWhiteSpace(SmtpHost) && SmtpPort is > 0 and <= 65535
        && !string.IsNullOrWhiteSpace(SmtpUser) && !string.IsNullOrWhiteSpace(SmtpPassword)
        && !string.IsNullOrWhiteSpace(SmtpFrom) && PublicBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    public bool IsPayOs => string.Equals(Provider, PayOsProvider, StringComparison.OrdinalIgnoreCase);

    public string OrdersDatabasePath => Path.Combine(ResolveDataDirectory(), "portal-orders.db3");

    public static PortalOptions FromEnvironment() => new()
    {
        PublicBaseUrl = (Environment.GetEnvironmentVariable("POS_PORTAL_PUBLIC_BASE_URL") ?? "").Trim(),
        DataDirectory = Environment.GetEnvironmentVariable("POS_PORTAL_DATA_DIR")?.Trim() ?? "",
        ReleasesDirectory = Environment.GetEnvironmentVariable("POS_PORTAL_RELEASES_DIR")?.Trim() ?? "",
        Provider = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("POS_PAYMENT_PROVIDER"))
            ? ManualProvider
            : Environment.GetEnvironmentVariable("POS_PAYMENT_PROVIDER")!.Trim(),
        PayOsClientId = Environment.GetEnvironmentVariable("POS_PAYOS_CLIENT_ID")?.Trim() ?? "",
        PayOsApiKey = Environment.GetEnvironmentVariable("POS_PAYOS_API_KEY")?.Trim() ?? "",
        PayOsChecksumKey = Environment.GetEnvironmentVariable("POS_PAYOS_CHECKSUM_KEY")?.Trim() ?? "",
        PayOsEndpoint = Environment.GetEnvironmentVariable("POS_PAYOS_API_ENDPOINT")?.Trim() ?? "",
        LicensePrivateKeyPem = PortalLicenseSigner.ResolvePrivateKey(Environment.GetEnvironmentVariable("POS_LICENSE_PRIVATE_KEY_PEM")),
        LicensePublicKeyPem = PortalLicenseSigner.ResolvePrivateKey(Environment.GetEnvironmentVariable("POS_LICENSE_PUBLIC_KEY_PEM")),
        AdminToken = Environment.GetEnvironmentVariable("POS_PORTAL_ADMIN_TOKEN")?.Trim() ?? "",
        BankTransferInfo = Environment.GetEnvironmentVariable("POS_PORTAL_BANK_TRANSFER_INFO") ?? "",
        SubscriptionPilotEnabled = Environment.GetEnvironmentVariable("POS_PORTAL_SUBSCRIPTION_PILOT") == "1",
        InsecureHttp = Environment.GetEnvironmentVariable("POS_PORTAL_INSECURE_HTTP") is { } insecure
            && insecure.Trim().ToLowerInvariant() is "1" or "true",
        SmtpHost = Environment.GetEnvironmentVariable("POS_PORTAL_SMTP_HOST")?.Trim() ?? "",
        SmtpPort = int.TryParse(Environment.GetEnvironmentVariable("POS_PORTAL_SMTP_PORT"), out var smtpPort) ? smtpPort : 587,
        SmtpUser = Environment.GetEnvironmentVariable("POS_PORTAL_SMTP_USER") ?? "",
        SmtpPassword = Environment.GetEnvironmentVariable("POS_PORTAL_SMTP_PASSWORD") ?? "",
        SmtpFrom = Environment.GetEnvironmentVariable("POS_PORTAL_SMTP_FROM") ?? "",
    };

    public string ResolveDataDirectory()
    {
        if (!string.IsNullOrWhiteSpace(DataDirectory)) return DataDirectory;
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(string.IsNullOrWhiteSpace(local) ? AppContext.BaseDirectory : local, "Pos.Portal");
    }

    public string ResolveReleasesDirectory() =>
        string.IsNullOrWhiteSpace(ReleasesDirectory)
            ? Path.Combine(ResolveDataDirectory(), "releases")
            : ReleasesDirectory;

    /// <summary>Why a buyer cannot complete a purchase yet, in operator-facing Vietnamese.</summary>
    public IReadOnlyList<string> PurchaseBlockers()
    {
        var blockers = new List<string>();
        if (string.IsNullOrWhiteSpace(LicensePrivateKeyPem))
            blockers.Add("Chưa cấu hình POS_LICENSE_PRIVATE_KEY_PEM nên chưa ký được file license.");
        if (IsPayOs)
        {
            if (string.IsNullOrWhiteSpace(PayOsClientId) || string.IsNullOrWhiteSpace(PayOsApiKey) || string.IsNullOrWhiteSpace(PayOsChecksumKey))
                blockers.Add("Chưa cấu hình POS_PAYOS_CLIENT_ID / POS_PAYOS_API_KEY / POS_PAYOS_CHECKSUM_KEY.");
            if (string.IsNullOrWhiteSpace(PublicBaseUrl))
                blockers.Add("Chưa cấu hình POS_PORTAL_PUBLIC_BASE_URL để nhận kết quả thanh toán.");
        }
        return blockers;
    }

    /// <summary>Absolute url for a path, or the path alone when no public base url is configured.</summary>
    public string AbsoluteUrl(string path)
    {
        if (string.IsNullOrWhiteSpace(PublicBaseUrl)) return path;
        return $"{PublicBaseUrl.TrimEnd('/')}/{path.TrimStart('/')}";
    }
}
