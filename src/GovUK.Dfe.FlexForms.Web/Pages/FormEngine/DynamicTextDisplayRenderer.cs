using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Web.Utilities;

namespace GovUK.Dfe.FlexForms.Web.Pages.FormEngine;

/// <summary>
/// Renders <c>dynamic-text-display</c> markdown with <c>{user.*}</c> and <c>{field.*}</c> placeholders.
/// </summary>
public sealed partial class DynamicTextDisplayRenderer(IFieldFormattingService fieldFormattingService)
{
    private const string FieldPrefix = "field.";

    public string Render(string? markdown, IReadOnlyDictionary<string, object> formData, ClaimsPrincipal? user)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return string.Empty;

        var text = Interpolate(markdown, formData, user);
        return MarkdownSafe.ToSafeGovUkHtml(text);
    }

    public string RenderPlainLabel(string? markdown, IReadOnlyDictionary<string, object> formData, ClaimsPrincipal? user)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return string.Empty;

        var text = Interpolate(markdown, formData, user);

        // Formatted answers are HTML-encoded; the label is encoded again when the row is rendered.
        return WebUtility.HtmlDecode(text).ReplaceLineEndings(" ").Trim();
    }

    private string Interpolate(
        string markdown,
        IReadOnlyDictionary<string, object> formData,
        ClaimsPrincipal? user)
    {
        var data = BuildInterpolationData(markdown, formData, user);

        // InterpolatedString prints a placeholder it can't resolve as raw text. Blank the bare ones here, one
        // occurrence at a time: the same key can appear bare and with a `?? fallback`, and the fallback must survive.
        // (Putting an empty value in `data` would be per key, and an empty value stops a fallback being used.)
        var resolved = PlaceholderRegex().Replace(markdown, match =>
            data.ContainsKey(match.Groups["key"].Value) || match.Groups["fallback"].Success
                ? match.Value
                : string.Empty);

        return new InterpolatedString(resolved).Render(data);
    }

    // Only the placeholders that have a value. Unresolved ones are left out; see Interpolate.
    private Dictionary<string, object> BuildInterpolationData(
        string markdown,
        IReadOnlyDictionary<string, object> formData,
        ClaimsPrincipal? user)
    {
        var data = new Dictionary<string, object>(StringComparer.Ordinal);
        AddUserValues(data, user);

        var lookup = formData as Dictionary<string, object> ?? formData.ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (Match match in PlaceholderRegex().Matches(markdown))
        {
            var key = match.Groups["key"].Value;
            if (data.ContainsKey(key))
                continue;

            if (key.StartsWith(FieldPrefix, StringComparison.Ordinal))
            {
                var fieldId = key[FieldPrefix.Length..];
                if (fieldFormattingService.HasFieldValue(fieldId, lookup))
                {
                    var formatted = fieldFormattingService.GetFormattedFieldValue(fieldId, lookup);
                    if (!string.IsNullOrWhiteSpace(formatted))
                    {
                        data[key] = StripMarkup(formatted);
                        continue;
                    }
                }
            }
        }

        return data;
    }

    private static void AddUserValues(Dictionary<string, object> data, ClaimsPrincipal? user)
    {
        if (user is null)
            return;

        var fullName = user.FindFirst(ClaimTypes.Name)?.Value
            ?? string.Join(' ', new[]
            {
                user.FindFirst(ClaimTypes.GivenName)?.Value,
                user.FindFirst(ClaimTypes.Surname)?.Value
            }.Where(part => !string.IsNullOrWhiteSpace(part)));

        var email = user.FindFirst(ClaimTypes.Email)?.Value;
        if (!string.IsNullOrWhiteSpace(fullName))
            data["user.fullName"] = fullName.Trim();
        if (!string.IsNullOrWhiteSpace(email))
            data["user.email"] = email.Trim();
    }

    private static string StripMarkup(string formatted)
    {
        var withNewlines = formatted
            .Replace("<br />", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br/>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br>", "\n", StringComparison.OrdinalIgnoreCase);
        return HtmlTagRegex().Replace(withNewlines, string.Empty).Trim();
    }

    // Same shape InterpolatedString accepts: whitespace is allowed inside the braces and around `??`.
    [GeneratedRegex(@"\{\s*(?<key>(?:field|user)\.[a-zA-Z0-9_-]+)\s*(?<fallback>\?\?[^}]*)?\}", RegexOptions.Compiled | RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex("<[^>]+>", RegexOptions.Compiled | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlTagRegex();
}

public sealed class ReadOnlyFieldPrefillResolver(
    DynamicTextDisplayRenderer renderer,
    IHttpContextAccessor httpContextAccessor) : IReadOnlyFieldPrefillResolver
{
    public string Resolve(string prefillTemplate, IReadOnlyDictionary<string, object> formData) =>
        renderer.RenderPlainLabel(prefillTemplate, formData, httpContextAccessor.HttpContext?.User);
}