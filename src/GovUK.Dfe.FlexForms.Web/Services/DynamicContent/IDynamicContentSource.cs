using Microsoft.AspNetCore.Http;

namespace GovUK.Dfe.FlexForms.Web.Services.DynamicContent;

/// <summary>
/// Supplies values for <c>{placeholders}</c> in <c>dynamic-text-display</c> content.
/// Template field answers are supplied separately. To add a new session-scoped key, register another source in
/// <c>ServiceCollectionExtensions</c>.
/// </summary>
public interface IDynamicContentSource
{
    /// <summary>
    /// The values this source can supply for the current request, keyed by the full placeholder key
    /// (for example <c>user.email</c>). Leave out anything that has no value so a <c>?? default</c> can apply.
    /// </summary>
    IReadOnlyDictionary<string, string> GetValues(HttpContext httpContext);
}
