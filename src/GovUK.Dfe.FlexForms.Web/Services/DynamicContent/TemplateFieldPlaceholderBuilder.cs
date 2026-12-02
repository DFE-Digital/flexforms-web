using System.Net;
using System.Text.RegularExpressions;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;

namespace GovUK.Dfe.FlexForms.Web.Services.DynamicContent;

public sealed partial class TemplateFieldPlaceholderBuilder(IFieldFormattingService fieldFormattingService) : ITemplateFieldPlaceholderBuilder
{
    private static readonly Regex HtmlTagPattern = HtmlTagRegex();

    public IReadOnlyDictionary<string, string> Build(FormTemplate template, IReadOnlyDictionary<string, object> formData)
    {
        if (formData.Count == 0)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var data = formData as Dictionary<string, object> ?? formData.ToDictionary(pair => pair.Key, pair => pair.Value);

        foreach (var fieldId in FormTemplateAnswerFields.CollectAnswerFieldIds(template))
        {
            if (!fieldFormattingService.HasFieldValue(fieldId, data))
            {
                continue;
            }

            var formatted = fieldFormattingService.GetFormattedFieldValue(fieldId, data);
            var plainText = ToPlainTextForMarkdown(formatted);
            if (string.IsNullOrWhiteSpace(plainText))
            {
                continue;
            }

            values[DynamicContentPlaceholders.FieldKey(fieldId)] = plainText;
        }

        return values;
    }

    internal static string ToPlainTextForMarkdown(string formatted)
    {
        if (string.IsNullOrWhiteSpace(formatted))
        {
            return string.Empty;
        }

        var withNewlines = formatted
            .Replace("<br />", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br/>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br>", "\n", StringComparison.OrdinalIgnoreCase);

        var withoutTags = HtmlTagPattern.Replace(withNewlines, string.Empty);
        return WebUtility.HtmlDecode(withoutTags).Trim();
    }

    [GeneratedRegex("<[^>]+>", RegexOptions.Compiled | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlTagRegex();
}