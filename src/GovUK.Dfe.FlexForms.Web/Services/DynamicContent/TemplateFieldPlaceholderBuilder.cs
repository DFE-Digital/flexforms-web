using System.Net;
using System.Text.RegularExpressions;
using GovUK.Dfe.FlexForms.Application.FormEngine;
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
        var data = BuildLookup(template, formData);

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

    /// <summary>
    /// Top-level accumulated answers plus values stored inside multi-collection item lists
    /// (when the field id is not present at the root of <paramref name="formData"/>).
    /// </summary>
    private Dictionary<string, object> BuildLookup(FormTemplate template, IReadOnlyDictionary<string, object> formData)
    {
        var lookup = formData as Dictionary<string, object> ?? formData.ToDictionary(pair => pair.Key, pair => pair.Value);

        foreach (var (listFieldId, itemFieldIds) in CollectionItemFieldIds(template))
        {
            var items = FormEngineCollectionItems.Read(lookup, listFieldId);
            if (items.Count == 0)
            {
                continue;
            }

            foreach (var itemFieldId in itemFieldIds)
            {
                if (fieldFormattingService.HasFieldValue(itemFieldId, lookup))
                {
                    continue;
                }

                var parts = new List<string>();
                foreach (var item in items)
                {
                    var itemData = item as Dictionary<string, object> ?? item.ToDictionary(pair => pair.Key, pair => pair.Value);
                    if (!fieldFormattingService.HasFieldValue(itemFieldId, itemData))
                    {
                        continue;
                    }

                    var plain = ToPlainTextForMarkdown(fieldFormattingService.GetFormattedFieldValue(itemFieldId, itemData));
                    if (!string.IsNullOrWhiteSpace(plain))
                    {
                        parts.Add(plain);
                    }
                }

                if (parts.Count > 0)
                {
                    lookup[itemFieldId] = string.Join(", ", parts);
                }
            }
        }

        return lookup;
    }

    private static IEnumerable<(string ListFieldId, IReadOnlyCollection<string> ItemFieldIds)> CollectionItemFieldIds(FormTemplate template)
    {
        foreach (var task in template.TaskGroups?.SelectMany(group => group.Tasks ?? []) ?? [])
        {
            foreach (var flow in task.Summary?.Flows ?? [])
            {
                if (string.IsNullOrWhiteSpace(flow.FieldId))
                {
                    continue;
                }

                var fieldIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var page in flow.Pages ?? [])
                {
                    foreach (var field in page.Fields ?? [])
                    {
                        if (string.IsNullOrWhiteSpace(field.FieldId) || FormFieldTypes.IsDisplayOnly(field.Type))
                        {
                            continue;
                        }

                        fieldIds.Add(field.FieldId);
                    }
                }

                if (fieldIds.Count > 0)
                {
                    yield return (flow.FieldId, fieldIds);
                }
            }
        }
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