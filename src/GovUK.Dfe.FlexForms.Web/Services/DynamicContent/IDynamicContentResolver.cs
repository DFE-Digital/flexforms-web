using Microsoft.AspNetCore.Http;

namespace GovUK.Dfe.FlexForms.Web.Services.DynamicContent;

public interface IDynamicContentResolver
{
    /// <summary>
    /// Fills in the <c>{placeholders}</c> in Markdown <paramref name="content"/> for the current request and returns
    /// Markdown. Values are escaped so they cannot add formatting.
    /// </summary>
    string Render(string? content, HttpContext httpContext);

    /// <summary>
    /// As <see cref="Render(string?, HttpContext)"/>, but <paramref name="valueOverrides"/> replace the values the
    /// sources supply for the same keys. Used to show recorded values, such as who signed, instead of the viewer's.
    /// </summary>
    string Render(string? content, HttpContext httpContext, IReadOnlyDictionary<string, string>? valueOverrides);
}
