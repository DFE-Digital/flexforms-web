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
        return new InterpolatedString(markdown).Render(data).ReplaceLineEndings(" ").Trim();
    }

    private Dictionary<string, object> BuildInterpolationData(
        string markdown,
        IReadOnlyDictionary<string, object> formData,
        ClaimsPrincipal? user)
    {
        var data = new Dictionary<string, object>(StringComparer.Ordinal);
        AddUserValues(data, user);

        var lookup = formData as Dictionary<string, object> ?? formData.ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (Match match in FieldPlaceholderRegex().Matches(markdown))
        {
            var fieldId = match.Groups["id"].Value;
            if (string.IsNullOrWhiteSpace(fieldId) || data.ContainsKey($"field.{fieldId}"))
                continue;

            if (!fieldFormattingService.HasFieldValue(fieldId, lookup))
                continue;

            var formatted = fieldFormattingService.GetFormattedFieldValue(fieldId, lookup);
            if (string.IsNullOrWhiteSpace(formatted))
                continue;

            data[$"field.{fieldId}"] = StripMarkup(formatted);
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

    [GeneratedRegex(@"\{field\.(?<id>[a-zA-Z0-9_-]+)(?:\s*\?\?[^}]*)?\}", RegexOptions.Compiled | RegexOptions.CultureInvariant)]
    private static partial Regex FieldPlaceholderRegex();

    [GeneratedRegex("<[^>]+>", RegexOptions.Compiled | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlTagRegex();
}