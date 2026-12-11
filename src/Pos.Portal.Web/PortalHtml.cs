using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Antiforgery;

namespace Pos.Portal.Web;

/// <summary>
/// Minimal HTML template engine: the markup lives in plain .html files under Html/, the server only fills
/// placeholders and toggles blocks. No Razor, no component library, no client framework.
///
/// Supported syntax:
///   {{name}}        escaped substitution
///   {{name|raw}}    raw substitution (server-built fragments only)
///   <!--if name--> … <!--endif-->
///   <!--unless name--> … <!--endunless-->
/// </summary>
public sealed partial class PortalHtml(string contentRoot)
{
    private readonly string _root = Path.Combine(contentRoot, "Html");
    private readonly Dictionary<string, string> _cache = new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\{\{\s*(?<key>[A-Za-z0-9_.]+)\s*(?:\|\s*raw\s*)?\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"\{\{\s*(?<key>[A-Za-z0-9_.]+)\s*\|\s*raw\s*\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex RawPlaceholderRegex();

    [GeneratedRegex(@"<!--\s*if\s+(?<key>[A-Za-z0-9_.]+)\s*-->(?<body>.*?)<!--\s*endif\s*-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex IfRegex();

    [GeneratedRegex(@"<!--\s*unless\s+(?<key>[A-Za-z0-9_.]+)\s*-->(?<body>.*?)<!--\s*endunless\s*-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex UnlessRegex();

    public string Load(string name)
    {
        if (_cache.TryGetValue(name, out var cached))
        {
            return cached;
        }

        var path = Path.Combine(_root, name + ".html");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Portal template '{name}' not found at {path}.", path);
        }

        var html = File.ReadAllText(path);
        _cache[name] = html;
        return html;
    }

    public string Render(string name, IDictionary<string, object?> model) => RenderHtml(Load(name), model);

    /// <summary>Wraps a page body in the shared layout.</summary>
    public string Page(string title, string content, IDictionary<string, object?> model)
    {
        var layoutModel = new Dictionary<string, object?>(model, StringComparer.Ordinal)
        {
            ["title"] = title,
            ["content"] = content
        };
        return Render("layout", layoutModel);
    }

    public static string RenderHtml(string html, IDictionary<string, object?> model)
    {
        // Blocks nest in a few pages, so resolve repeatedly until the markup stops changing.
        for (var pass = 0; pass < 12; pass++)
        {
            var before = html;
            html = IfRegex().Replace(html, match =>
                Truthy(model, match.Groups["key"].Value) ? match.Groups["body"].Value : string.Empty);
            html = UnlessRegex().Replace(html, match =>
                Truthy(model, match.Groups["key"].Value) ? string.Empty : match.Groups["body"].Value);
            if (ReferenceEquals(before, html) || before == html)
            {
                break;
            }
        }

        html = RawPlaceholderRegex().Replace(html, match =>
        {
            model.TryGetValue(match.Groups["key"].Value, out var value);
            return value?.ToString() ?? string.Empty;
        });

        return PlaceholderRegex().Replace(html, match =>
        {
            model.TryGetValue(match.Groups["key"].Value, out var value);
            return Escape(value?.ToString());
        });
    }

    public static string Escape(string? value) => value is null
        ? string.Empty
        : value.Replace("&", "&amp;", StringComparison.Ordinal)
               .Replace("<", "&lt;", StringComparison.Ordinal)
               .Replace(">", "&gt;", StringComparison.Ordinal)
               .Replace("\"", "&quot;", StringComparison.Ordinal)
               .Replace("'", "&#39;", StringComparison.Ordinal);

    private static bool Truthy(IDictionary<string, object?> model, string key)
    {
        if (!model.TryGetValue(key, out var value))
        {
            return false;
        }

        return value switch
        {
            null => false,
            bool flag => flag,
            string text => !string.IsNullOrWhiteSpace(text),
            int number => number != 0,
            _ => true
        };
    }

    /// <summary>Hidden antiforgery field for a plain HTML form.</summary>
    public static string AntiforgeryField(HttpContext context, IAntiforgery antiforgery)
    {
        var tokens = antiforgery.GetAndStoreTokens(context);
        var builder = new StringBuilder();
        builder.Append("<input type=\"hidden\" name=\"").Append(Escape(tokens.FormFieldName))
               .Append("\" value=\"").Append(Escape(tokens.RequestToken)).Append("\" />");
        return builder.ToString();
    }
}
