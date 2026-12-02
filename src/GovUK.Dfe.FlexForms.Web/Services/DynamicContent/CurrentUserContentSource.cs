using Microsoft.AspNetCore.Http;

namespace GovUK.Dfe.FlexForms.Web.Services.DynamicContent;

/// <summary>
/// Supplies session placeholder values from the current user's claims. Keys are chosen by this source, not the domain catalogue.
/// </summary>
public sealed class CurrentUserContentSource : IDynamicContentSource
{
    public const string FullNameKey = "user.fullName";
    public const string EmailKey = "user.email";

    public IReadOnlyDictionary<string, string> GetValues(HttpContext httpContext)
    {
        var user = CurrentUserDetails.From(httpContext.User);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        if (user.FullName is { } fullName)
        {
            values[FullNameKey] = fullName;
        }

        if (user.Email is { } email)
        {
            values[EmailKey] = email;
        }

        return values;
    }
}
