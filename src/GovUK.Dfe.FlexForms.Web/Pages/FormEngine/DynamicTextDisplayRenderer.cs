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

        var data = BuildInterpolationData(markdown, formData, user);
        var text = new InterpolatedString(markdown).Render(data);
        return MarkdownSafe.ToSafeGovUkHtml(text);
    }

    public string RenderPlainLabel(string? markdown, IReadOnlyDictionary<string, object> formData, ClaimsPrincipal? user)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return string.Empty;

        var data = BuildInterpolationData(markdown, formData, user);
        var text = new InterpolatedString(markdown).Render(data);

        // Formatted answers are HTML-encoded; the label is encoded again when the row is rendered.
        return WebUtility.HtmlDecode(text).ReplaceLineEndings(" ").Trim();
    }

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

            // InterpolatedString prints an unresolved placeholder as raw text. Blank it, unless the author gave a
            // `?? fallback`: a value here (even empty) would stop the fallback being used.
            if (!match.Groups["fallback"].Success)
                data[key] = string.Empty;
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