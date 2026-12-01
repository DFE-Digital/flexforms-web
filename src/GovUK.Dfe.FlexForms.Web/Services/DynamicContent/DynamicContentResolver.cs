using System.Text;
using System.Text.RegularExpressions;
using GovUK.Dfe.FlexForms.Domain.Models;
using GovUK.Dfe.FlexForms.Web.Pages.FormEngine;
using Microsoft.AspNetCore.Http;

namespace GovUK.Dfe.FlexForms.Web.Services.DynamicContent;

/// <summary>
/// Fills in <c>{placeholders}</c> using the registered <see cref="IDynamicContentSource"/>s.
/// <list type="bullet">
/// <item>A known placeholder with a value is replaced by that value.</item>
/// <item>A known placeholder with no value is replaced by its <c>?? default</c>, or by nothing when it has none.</item>
/// <item>Anything else in braces is left exactly as written.</item>
/// </list>
/// </summary>
public sealed partial class DynamicContentResolver(IEnumerable<IDynamicContentSource> sources) : IDynamicContentResolver
{
    // Characters that mean something in Markdown. A backslash before any ASCII punctuation is shown literally.
    private const string MarkdownSpecialCharacters = "\\`*_[]<>#|~+-.!()";

    public string Render(string? content, HttpContext httpContext) => Render(content, httpContext, null);

    public string Render(string? content, HttpContext httpContext, IReadOnlyDictionary<string, string>? valueOverrides)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            Add(values, source.GetValues(httpContext));
        }

        // Applied last so they win over the sources, for example to show who signed rather than who is viewing.
        if (valueOverrides is not null)
        {
            Add(values, valueOverrides);
        }

        // Done on the template, before values go in, so a value can never be mistaken for a placeholder.
        var template = TagWithoutDefaultPattern().Replace(content, match =>
        {
            var key = match.Groups["key"].Value;
            return DynamicContentPlaceholders.IsKnown(key) && !values.ContainsKey(key)
                ? string.Empty
                : match.Value;
        });

        return new InterpolatedString(template).Render(values);
    }

    private static void Add(Dictionary<string, object> values, IReadOnlyDictionary<string, string> source)
    {
        foreach (var (key, value) in source)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                values[key] = EscapeMarkdown(value.Trim());
            }
        }
    }

    internal static string EscapeMarkdown(string value)
    {
        var escaped = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (MarkdownSpecialCharacters.Contains(character))
            {
                escaped.Append('\\');
            }

            escaped.Append(character);
        }

        return escaped.ToString();
    }

    // {key} with no "?? default". The key stops at "?", so tags with a default never match.
    [GeneratedRegex(@"\{\s*(?<key>[^{}?]*?)\s*\}")]
    private static partial Regex TagWithoutDefaultPattern();
}
