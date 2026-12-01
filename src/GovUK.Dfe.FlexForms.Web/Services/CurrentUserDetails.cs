using System.Security.Claims;

namespace GovUK.Dfe.FlexForms.Web.Services;

/// <summary>
/// The signed-in user's name and email, read from their claims. Used to fill in
/// <c>{user.fullName}</c> and <c>{user.email}</c> placeholders and to record who signed a declaration.
/// </summary>
public sealed record CurrentUserDetails(string? FullName, string? Email)
{
    /// <summary>
    /// Full name is built from the given name and surname claims, falling back to the name claim.
    /// Email comes from the email claim, falling back to the "email" claim used by some identity providers.
    /// </summary>
    public static CurrentUserDetails From(ClaimsPrincipal? user)
    {
        if (user is null)
        {
            return new CurrentUserDetails(null, null);
        }

        var givenName = user.FindFirst(ClaimTypes.GivenName)?.Value?.Trim();
        var surname = user.FindFirst(ClaimTypes.Surname)?.Value?.Trim();

        var fullName = string.Join(
            " ",
            new[] { givenName, surname }.Where(part => !string.IsNullOrWhiteSpace(part)));

        if (string.IsNullOrWhiteSpace(fullName))
        {
            fullName = user.FindFirst(ClaimTypes.Name)?.Value?.Trim();
        }

        var email = (user.FindFirst(ClaimTypes.Email)?.Value
                     ?? user.FindFirst("email")?.Value)?.Trim();

        return new CurrentUserDetails(
            string.IsNullOrWhiteSpace(fullName) ? null : fullName,
            string.IsNullOrWhiteSpace(email) ? null : email);
    }
}
