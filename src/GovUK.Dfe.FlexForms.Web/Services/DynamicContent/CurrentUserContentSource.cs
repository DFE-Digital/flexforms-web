using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.AspNetCore.Http;

namespace GovUK.Dfe.FlexForms.Web.Services.DynamicContent;

/// <summary>
/// Supplies <c>{user.fullName}</c> and <c>{user.email}</c> from the signed-in user's claims.
/// </summary>
public sealed class CurrentUserContentSource : IDynamicContentSource
{
    public IReadOnlyDictionary<string, string> GetValues(HttpContext httpContext)
    {
        var user = CurrentUserDetails.From(httpContext.User);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        if (user.FullName is { } fullName)
        {
            values[DynamicContentPlaceholders.UserFullName] = fullName;
        }

        if (user.Email is { } email)
        {
            values[DynamicContentPlaceholders.UserEmail] = email;
        }

        return values;
    }
}
