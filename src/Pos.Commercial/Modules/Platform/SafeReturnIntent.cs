namespace Pos.Commercial.Modules.Platform;

public static class SafeReturnIntent
{
    public const int MaxLength = 1024;
    public const string DefaultPath = "/portal";

    private static readonly string[] AllowedPrefixes =
    [
        "/fit", "/offers", "/trial", "/activation", "/support", "/portal"
    ];

    public static bool TryNormalize(string? candidate, out string destination)
    {
        destination = DefaultPath;
        if (string.IsNullOrWhiteSpace(candidate)) return true;

        var value = candidate.Trim();
        if (value.Length > MaxLength || !value.StartsWith('/') ||
            value.StartsWith("//", StringComparison.Ordinal) ||
            value.StartsWith("/\\", StringComparison.Ordinal) ||
            value.Contains('\r') || value.Contains('\n') ||
            Uri.TryCreate(value, UriKind.Absolute, out _))
            return false;

        var path = value.Split('?', '#')[0];
        if (!AllowedPrefixes.Any(prefix =>
                path.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase)))
            return false;

        destination = value;
        return true;
    }
}
