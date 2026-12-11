namespace Pos.Uno.Presentation;

public static class ProductImageHelper
{
    public static string? ResolveUri(string? image)
    {
        if (string.IsNullOrWhiteSpace(image))
        {
            return null;
        }

        var trimmed = image.Trim();
        if (trimmed.StartsWith("ms-appx://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        var normalized = trimmed.Replace('\\', '/').TrimStart('/');
        if (normalized.StartsWith("img/products/", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["img/products/".Length..];
        }

        return $"ms-appx:///Assets/img/products/{normalized}";
    }
}
