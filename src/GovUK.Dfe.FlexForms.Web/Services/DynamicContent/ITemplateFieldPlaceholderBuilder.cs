using GovUK.Dfe.FlexForms.Domain.Models;

namespace GovUK.Dfe.FlexForms.Web.Services.DynamicContent;

/// <summary>
/// Builds <c>{field.fieldId}</c> values from the current application answers for <c>dynamic-text-display</c> content.
/// </summary>
public interface ITemplateFieldPlaceholderBuilder
{
    IReadOnlyDictionary<string, string> Build(FormTemplate template, IReadOnlyDictionary<string, object> formData);
}