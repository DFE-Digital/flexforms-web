using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using PageModel = GovUK.Dfe.FlexForms.Domain.Models.Page;

namespace GovUK.Dfe.FlexForms.Application.FormEngine;

/// <summary>
/// Finds saved answers to questions that the current answers hide, so a save can drop them.
/// <para>
/// A page is hidden when a <c>hide</c> or <c>skip</c> action for it fires, or when it has a <c>show</c> rule and no
/// <c>show</c> action for it fires. A field is hidden the same way with <c>hide</c>/<c>show</c>. When both fire, the
/// action with the higher priority number wins (the orchestrator applies actions in priority order). A page or field
/// that only has <c>hide</c> or <c>skip</c> rules stays visible until one fires. That is stricter than the page
/// defaults in <c>ConditionalLogicOrchestrator</c>, which start every targeted page hidden: this only removes answers
/// the form also hides.
/// </para>
/// <para>
/// Removing an answer can change which rules fire (a later question may depend on it), so visibility is worked out
/// again after each pass until nothing more is removed. If any rule fails to evaluate, nothing is removed.
/// </para>
/// </summary>
internal static class HiddenAnswerPruner
{
    private const int MaxPasses = 10;

    /// <param name="template">Template whose conditional logic decides visibility.</param>
    /// <param name="pages">Pages whose questions may be removed.</param>
    /// <param name="evaluationData">
    /// Answers the rules read. Removed answers are taken out of this dictionary as passes run.
    /// </param>
    /// <param name="isRemovable">Whether an answer key may be removed (for example, it belongs to the item).</param>
    /// <param name="keepField">Fields never removed, such as uploads.</param>
    /// <returns>The field ids removed from <paramref name="evaluationData"/>, in removal order.</returns>
    public static async Task<IReadOnlyList<string>> RemoveHiddenAnswersAsync(
        FormTemplate template,
        IReadOnlyList<PageModel> pages,
        Dictionary<string, object> evaluationData,
        Func<string, bool> isRemovable,
        Func<Field, bool> keepField,
        IConditionalLogicOrchestrator orchestrator,
        ConditionalLogicContext context)
    {
        var removed = new List<string>();
        if (template.ConditionalLogic is not { Count: > 0 } || pages.Count == 0)
            return removed;

        for (var pass = 0; pass < MaxPasses; pass++)
        {
            var hidden = await FindHiddenFieldIdsAsync(template, pages, evaluationData, keepField, orchestrator, context);
            if (hidden is null)
                return [];

            var toRemove = hidden.Where(id => isRemovable(id) && evaluationData.ContainsKey(id)).ToList();
            if (toRemove.Count == 0)
                break;

            foreach (var id in toRemove)
            {
                evaluationData.Remove(id);
                removed.Add(id);
            }
        }

        return removed;
    }

    /// <summary>
    /// Field ids on <paramref name="pages"/> that <paramref name="data"/> hides (one pass), or <c>null</c> when the
    /// rules could not all be evaluated. A field on more than one page counts as hidden only if every page hides it.
    /// </summary>
    public static async Task<HashSet<string>?> FindHiddenFieldIdsAsync(
        FormTemplate template,
        IReadOnlyList<PageModel> pages,
        Dictionary<string, object> data,
        Func<Field, bool> keepField,
        IConditionalLogicOrchestrator orchestrator,
        ConditionalLogicContext context)
    {
        var hiddenFieldIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (template.ConditionalLogic is not { Count: > 0 } || pages.Count == 0)
            return hiddenFieldIds;

        var state = await orchestrator.ApplyConditionalLogicAsync(template, data, context);
        var result = state.EvaluationResult;
        if (result is null || result.Errors.Count > 0)
            return null;

        var rules = template.ConditionalLogic.Where(r => r.Enabled && r.AffectedElements != null).ToList();
        var firedPages = LastFired(result, "page");
        var firedFields = LastFired(result, "field");

        var visibleFieldIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in pages)
        {
            if (page?.Fields == null)
                continue;

            var pageHidden = IsHidden(page.PageId, "page", firedPages, rules);
            foreach (var field in page.Fields)
            {
                if (string.IsNullOrEmpty(field.FieldId))
                    continue;

                if (keepField(field))
                    visibleFieldIds.Add(field.FieldId);
                else if (pageHidden || IsHidden(field.FieldId, "field", firedFields, rules))
                    hiddenFieldIds.Add(field.FieldId);
                else
                    visibleFieldIds.Add(field.FieldId);
            }
        }

        hiddenFieldIds.ExceptWith(visibleFieldIds);
        return hiddenFieldIds;
    }

    /// <summary>Last action (by priority) that fired for each element of the given type.</summary>
    private static Dictionary<string, string> LastFired(ConditionalLogicResult result, string elementType)
    {
        var fired = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in result.Actions.OrderBy(a => a.Priority))
        {
            var element = action.Element;
            if (!string.Equals(element.ElementType, elementType, StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrEmpty(element.ElementId))
            {
                continue;
            }

            var name = element.Action?.ToLowerInvariant();
            if (name is "show" or "hide")
                fired[element.ElementId] = name;
            else if (name == "skip" && elementType == "page")
                fired[element.ElementId] = "hide";
        }

        return fired;
    }

    private static bool IsHidden(
        string elementId,
        string elementType,
        IReadOnlyDictionary<string, string> fired,
        IReadOnlyList<ConditionalLogic> rules)
    {
        if (fired.TryGetValue(elementId, out var action))
            return action == "hide";

        return rules.Any(rule => rule.AffectedElements.Any(e =>
            string.Equals(e.ElementType, elementType, StringComparison.OrdinalIgnoreCase)
            && string.Equals(e.ElementId, elementId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(e.Action, "show", StringComparison.OrdinalIgnoreCase)));
    }
}
