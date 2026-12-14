using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;

namespace GovUK.Dfe.FlexForms.Application.FormEngine;

/// <summary>
/// Completion rules shared by manual task completion and automatic task completion.
/// </summary>
public static class TaskCompletionCriteria
{
    /// <summary>
    /// Returns a message for everything that stops the task being complete. Empty when the task is complete.
    /// </summary>
    public static List<string> CollectErrors(
        TaskModel task,
        FormTemplate template,
        Dictionary<string, object> formData,
        FormEngineVisibilityEvaluator visibility,
        IFieldRequirementService fieldRequirementService,
        ILogger logger)
    {
        var errorLines = new List<string>();
        var missingFieldsWithMessages = fieldRequirementService.GetMissingRequiredFieldsWithMessages(
            task,
            template,
            formData,
            visibility.IsFieldHidden,
            visibility.IsPageHidden);

        errorLines.AddRange(missingFieldsWithMessages.Values);

        if (task.Summary?.Mode?.Equals("multiCollectionFlow", StringComparison.OrdinalIgnoreCase) != true
            || task.Summary.Flows == null
            || !task.Summary.Flows.Any())
        {
            return errorLines;
        }

        foreach (var flow in task.Summary.Flows)
        {
            var items = FormEngineCollectionItems.Read(formData, flow.FieldId);
            var requiredMin = flow.MinItems ?? 1;
            var flowTitle = string.IsNullOrWhiteSpace(flow.Title)
                ? (string.IsNullOrWhiteSpace(task.TaskName) ? "this section" : task.TaskName)
                : flow.Title;

            if (items.Count < requiredMin)
            {
                errorLines.Add($"• Add at least {requiredMin} item(s) to {flowTitle}");
                logger.LogInformation(
                    "Collection flow '{FlowId}' requires at least {MinItems} items but has {Count}",
                    flow.FlowId,
                    requiredMin,
                    items.Count);
            }

            if (flow.Pages == null || items.Count == 0)
                continue;

            foreach (var item in items)
            {
                var itemVisibilityData = BuildItemVisibilityData(formData, item);
                var visiblePages = flow.Pages
                    .Where(page => page?.Fields != null && !visibility.IsPageHiddenForItem(page.PageId, itemVisibilityData))
                    .ToList();

                var requiredFieldIds = visiblePages
                    .SelectMany(p => p.Fields)
                    .Where(f => fieldRequirementService.IsFieldRequired(f, template))
                    .Select(f => f.FieldId)
                    .ToList();
                visibility.EnsureItemFieldVisibility(itemVisibilityData, requiredFieldIds);

                var itemHasMissingFields = visiblePages
                    .SelectMany(page => page.Fields)
                    .Where(field => fieldRequirementService.IsFieldRequired(field, template))
                    .Where(field => !visibility.IsFieldHiddenForItem(field.FieldId, itemVisibilityData))
                    .Any(field =>
                    {
                        var hasValue = item.TryGetValue(field.FieldId, out var val)
                                       && TaskDataPresence.HasValue(val);
                        return !hasValue;
                    });

                if (!itemHasMissingFields)
                    continue;

                errorLines.Add($"Complete all required questions for each item in {flowTitle}");
                logger.LogInformation("Collection flow '{FlowId}' has an item with incomplete required fields", flow.FlowId);
                break;
            }
        }

        return errorLines;
    }

    internal static Dictionary<string, object> BuildItemVisibilityData(
        Dictionary<string, object> rootFormData,
        Dictionary<string, object> item)
    {
        var merged = new Dictionary<string, object>(rootFormData);
        foreach (var (key, value) in item)
            merged[key] = value;
        return merged;
    }
}
