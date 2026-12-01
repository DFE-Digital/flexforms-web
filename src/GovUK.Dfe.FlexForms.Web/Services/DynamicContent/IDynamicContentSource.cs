using Microsoft.AspNetCore.Http;

namespace GovUK.Dfe.FlexForms.Web.Services.DynamicContent;

/// <summary>
/// Supplies values for <c>{placeholders}</c> in <c>dynamic-text-display</c> content.
/// To add a new kind of dynamic content, add its keys to <c>DynamicContentPlaceholders</c> and return their values
/// from a new source registered in <c>ServiceCollectionExtensions</c>.
/// </summary>
public interface IDynamicContentSource
{
    /// <summary>
    /// The values this source can supply for the current request, keyed by the full placeholder key
    /// (for example <c>user.email</c>). Leave out anything that has no value so a <c>?? default</c> can apply.
    /// </summary>
    IReadOnlyDictionary<string, string> GetValues(HttpContext httpContext);
}
