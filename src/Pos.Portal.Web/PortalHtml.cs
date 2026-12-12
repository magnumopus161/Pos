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
///
/// Blocks nest: every open marker is closed by its own end marker, innermost first.
/// </summary>
public sealed partial class PortalHtml(string contentRoot)
{
    private readonly string _root = Path.Combine(contentRoot, "Html");
    private readonly Dictionary<string, string> _cache = new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\{\{\s*(?<key>[A-Za-z0-9_.]+)\s*(?:\|\s*raw\s*)?\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"\{\{\s*(?<key>[A-Za-z0-9_.]+)\s*\|\s*raw\s*\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex RawPlaceholderRegex();

    [GeneratedRegex(@"<!--\s*(?<kind>if|unless|endif|endunless)\s*(?:(?<key>[A-Za-z0-9_.]+))?\s*-->", RegexOptions.CultureInvariant)]
    private static partial Regex BlockRegex();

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
        html = EvaluateBlocks(html, model);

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

    /// <summary>Renders block markers recursively so nested blocks pair with their own end marker.</summary>
    private static string EvaluateBlocks(string html, IDictionary<string, object?> model)
    {
        var builder = new StringBuilder(html.Length);
        RenderRange(html, 0, model, null, builder, out _);
        return builder.ToString();
    }

    private static void RenderRange(string html, int position, IDictionary<string, object?> model,
        string? stopAt, StringBuilder output, out int nextPosition)
    {
        var index = position;
        while (index < html.Length)
        {
            var match = BlockRegex().Match(html, index);
            if (!match.Success)
            {
                output.Append(html, index, html.Length - index);
                nextPosition = html.Length;
                return;
            }

            output.Append(html, index, match.Index - index);
            index = match.Index + match.Length;

            var kind = match.Groups["kind"].Value;
            if (kind is "endif" or "endunless")
            {
                if (stopAt == kind)
                {
                    nextPosition = index;
                    return;
                }

                // Unbalanced end marker: drop it and keep rendering the current range.
                continue;
            }

            var key = match.Groups["key"].Value;
            var truthy = key.Length > 0 && Truthy(model, key);
            var keep = kind == "if" ? truthy : !truthy;
            var body = new StringBuilder();
            RenderRange(html, index, model, kind == "if" ? "endif" : "endunless", body, out index);
            if (keep)
            {
                output.Append(body);
            }
        }

        nextPosition = index;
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
