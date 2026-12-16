using System.Text.Json;
using System.Text.Json.Nodes;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging;

namespace GovUK.Dfe.FlexForms.Application.Dashboard;

/// <summary>
/// Works out, for one application, which items each derived collection flow (repeated pages) lists now.
/// Answers on repeated pages are stored per item as <c>{flowFieldId}_data_{itemId}</c> and are not removed when the
/// item leaves its source list, so the dashboard reads them through this list: in source-list order, and only for
/// items the source list still holds (the same items the task's own page shows).
/// </summary>
public static class DashboardDerivedItems
{
    /// <summary>All derived collection flows in <paramref name="template"/> that have a field id and a source.</summary>
    public static IReadOnlyList<DerivedCollectionFlowConfiguration> FlowsOf(FormTemplate? template) =>
        template?.TaskGroups?
            .SelectMany(group => group.Tasks ?? [])
            .SelectMany(task => task.Summary?.DerivedFlows ?? [])
            .Where(flow => !string.IsNullOrWhiteSpace(flow.FieldId) && !string.IsNullOrWhiteSpace(flow.SourceFieldId))
            .ToList()
        ?? [];

    /// <summary>
    /// Maps each flow's field id to the ids of its current items, in source-list order. A flow whose source is
    /// empty or missing maps to an empty list, so none of its stored answers are shown.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> CurrentItemIds(
        IReadOnlyList<DerivedCollectionFlowConfiguration> flows,
        IReadOnlyDictionary<string, object> formData,
        IDerivedCollectionFlowService derivedCollectionFlowService,
        ILogger logger)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var flow in flows)
        {
            if (result.ContainsKey(flow.FieldId))
                continue;

            try
            {
                var sourceData = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                if (formData.TryGetValue(flow.SourceFieldId, out var sourceValue) && sourceValue is not null)
                    sourceData[flow.SourceFieldId] = ToSourceText(sourceValue);

                result[flow.FieldId] = derivedCollectionFlowService
                    .GenerateItemsFromSourceField(flow.SourceFieldId, sourceData, flow)
                    .Select(item => item.Id)
                    .Where(id => !string.IsNullOrEmpty(id))
                    // No de-duplication: the task page lists repeated items too (two sample items with the same
                    // establishment), and item-number paths must point at the same position it shows.
                    .ToList();
            }
            catch (Exception ex)
            {
                // Leave the flow out: the reader then falls back to every stored answer for it.
                logger.LogWarning(
                    ex,
                    "Could not work out the current items of derived flow {FlowId} for a dashboard row",
                    flow.FlowId);
            }
        }

        return result;
    }

    /// <summary>
    /// <see cref="DashboardAnswerReader.ParseFormData"/> turns JSON arrays into lists (objects inside them into raw
    /// JSON text). The derived flow service reads the source as JSON text, as the form engine stores it, so lists are
    /// written back to a JSON array with object text embedded as objects.
    /// </summary>
    internal static object ToSourceText(object value) =>
        value switch
        {
            string s => s,
            IEnumerable<object> list => ToJsonArray(list).ToJsonString(),
            _ => value.ToString() ?? string.Empty
        };

    private static JsonArray ToJsonArray(IEnumerable<object> list)
    {
        var array = new JsonArray();
        foreach (var entry in list)
            array.Add(ToJsonNode(entry));
        return array;
    }

    private static JsonNode? ToJsonNode(object? entry)
    {
        switch (entry)
        {
            case null:
                return null;
            case string s:
                var trimmed = s.TrimStart();
                if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
                {
                    try
                    {
                        return JsonNode.Parse(s);
                    }
                    catch (JsonException)
                    {
                        // Not JSON after all: keep it as a string.
                    }
                }

                return JsonValue.Create(s);
            case IEnumerable<object> nested:
                return ToJsonArray(nested);
            default:
                return JsonSerializer.SerializeToNode(entry);
        }
    }
}
