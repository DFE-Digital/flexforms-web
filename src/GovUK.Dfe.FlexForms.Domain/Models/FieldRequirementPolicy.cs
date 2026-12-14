using GovUK.Dfe.FlexForms.Domain.FormEngine;

namespace GovUK.Dfe.FlexForms.Domain.Models;

/// <summary>
/// Whether a question must be answered. Pure template rule shared by validation and auto-completion.
/// </summary>
public static class FieldRequirementPolicy
{
    private const string Required = "required";

    public static bool IsRequired(Field field, FormTemplate template)
    {
        if (FormFieldTypes.IsDisplayOnly(field.Type))
            return false;

        if (field.Validations?.Any(v => string.Equals(v.Type, Required, StringComparison.OrdinalIgnoreCase)) == true)
            return true;

        if (field.Required.HasValue)
            return field.Required.Value;

        return string.Equals(template.DefaultFieldRequirementPolicy, Required, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// True when the task has a visible required question, a list needing at least one item, or repeated pages.
    /// Null predicates mean nothing is hidden (template-only check).
    /// </summary>
    public static bool HasVisibleRequirements(
        Task task,
        FormTemplate template,
        Func<string, bool>? isFieldHidden,
        Func<string, bool>? isPageHidden)
    {
        var hasRequiredField = (task.Pages ?? [])
            .Where(p => p != null && isPageHidden?.Invoke(p.PageId) != true)
            .SelectMany(p => p.Fields ?? [])
            .Any(f => isFieldHidden?.Invoke(f.FieldId) != true && IsRequired(f, template));
        if (hasRequiredField)
            return true;

        var summary = task.Summary;
        return (FormStepPolicy.IsCollectionFlowSummary(task)
                && summary?.Flows?.Any(f => (f.MinItems ?? 1) > 0) == true)
               || (FormStepPolicy.IsDerivedCollectionFlowSummary(task)
                   && summary?.DerivedFlows is { Count: > 0 });
    }
}
