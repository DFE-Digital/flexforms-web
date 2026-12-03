using System.Net;
using System.Text.RegularExpressions;
using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;

namespace GovUK.Dfe.FlexForms.Web.Services.DynamicContent;

public sealed partial class TemplateFieldPlaceholderBuilder(
    IFieldFormattingService fieldFormattingService,
    IDerivedCollectionFlowService derivedCollectionFlowService) : ITemplateFieldPlaceholderBuilder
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
    /// and derived-flow declaration JSON (when the field id is not already on the root dictionary).
    /// </summary>
    private Dictionary<string, object> BuildLookup(FormTemplate template, IReadOnlyDictionary<string, object> formData)
    {
        var lookup = new Dictionary<string, object>(formData);

        MergeMultiCollectionAnswers(template, lookup);
        MergeDerivedFlowAnswers(template, lookup);

        return lookup;
    }

    private void MergeMultiCollectionAnswers(FormTemplate template, Dictionary<string, object> lookup)
    {
        foreach (var (listFieldId, itemFieldIds) in MultiCollectionFieldIds(template))
        {
            var items = FormEngineCollectionItems.Read(lookup, listFieldId);
            if (items.Count == 0)
            {
                continue;
            }

            MergeAggregatedAnswers(lookup, itemFieldIds, items.Select(item =>
                item as Dictionary<string, object> ?? item.ToDictionary(pair => pair.Key, pair => pair.Value)));
        }
    }

    private void MergeDerivedFlowAnswers(FormTemplate template, Dictionary<string, object> lookup)
    {
        foreach (var task in template.TaskGroups?.SelectMany(group => group.Tasks ?? []) ?? [])
        {
            foreach (var flow in task.Summary?.DerivedFlows ?? [])
            {
                if (string.IsNullOrWhiteSpace(flow.FieldId) || string.IsNullOrWhiteSpace(flow.SourceFieldId))
                {
                    continue;
                }

                var itemFieldIds = AnswerFieldIdsFromPages(flow.Pages);
                if (itemFieldIds.Count == 0)
                {
                    continue;
                }

                var items = derivedCollectionFlowService.GenerateItemsFromSourceField(flow.SourceFieldId, lookup, flow) ?? [];
                if (items.Count == 0)
                {
                    continue;
                }

                MergeAggregatedAnswers(lookup, itemFieldIds, items.Select(item =>
                    derivedCollectionFlowService.GetItemDeclarationData(flow.FieldId, item.Id, lookup)));
            }
        }
    }

    private void MergeAggregatedAnswers(
        Dictionary<string, object> lookup,
        IReadOnlyCollection<string> itemFieldIds,
        IEnumerable<Dictionary<string, object>> itemDictionaries)
    {
        foreach (var itemFieldId in itemFieldIds)
        {
            if (lookup.ContainsKey(itemFieldId))
            {
                continue;
            }

            var parts = new List<string>();
            foreach (var itemData in itemDictionaries)
            {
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
                lookup[itemFieldId] = WebUtility.HtmlEncode(string.Join(", ", parts));
            }
        }
    }

    private static IEnumerable<(string ListFieldId, IReadOnlyCollection<string> ItemFieldIds)> MultiCollectionFieldIds(FormTemplate template)
    {
        foreach (var task in template.TaskGroups?.SelectMany(group => group.Tasks ?? []) ?? [])
        {
            foreach (var flow in task.Summary?.Flows ?? [])
            {
                if (string.IsNullOrWhiteSpace(flow.FieldId))
                {
                    continue;
                }

                var fieldIds = AnswerFieldIdsFromPages(flow.Pages);
                if (fieldIds.Count > 0)
                {
                    yield return (flow.FieldId, fieldIds);
                }
            }
        }
    }

    private static HashSet<string> AnswerFieldIdsFromPages(IReadOnlyList<Page>? pages)
    {
        var fieldIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in pages ?? [])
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

        return fieldIds;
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