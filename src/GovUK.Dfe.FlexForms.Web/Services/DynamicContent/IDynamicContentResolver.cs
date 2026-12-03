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
    /// As <see cref="Render(string?, HttpContext)"/>, but <paramref name="valueOverrides"/> replace values for the
    /// same keys (for example <c>{field.fieldId}</c> from saved answers).
    /// </summary>
    string Render(string? content, HttpContext httpContext, IReadOnlyDictionary<string, string>? valueOverrides);
}
