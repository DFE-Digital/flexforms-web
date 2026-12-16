using System.Globalization;
using GovUK.Dfe.FlexForms.Api.Client.Security;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;

namespace GovUK.Dfe.FlexForms.Web.Security;

/// <summary>
/// Token strategy for a platform handoff session. The subject token is the API-sealed handoff assertion (opaque,
/// not a JWT), kept in the cookie ticket or, on Test Authentication tenants, in the session. It cannot be
/// refreshed: when it expires the session ends and the SuperAdmin opens the tenant from the Ledger again.
/// </summary>
public sealed class PlatformHandoffAuthenticationStrategy : IAuthenticationSchemeStrategy
{
    public string SchemeName => PlatformHandoffDefaults.AuthenticationType;

    public async Task<TokenInfo> GetExternalIdpTokenAsync(HttpContext context)
    {
        var token = context.Session.GetString("TestAuth:Token");
        if (string.IsNullOrEmpty(token) || context.Session.GetString(PlatformHandoffDefaults.SessionFlagKey) != "true")
            token = await context.GetTokenAsync("id_token");

        if (string.IsNullOrEmpty(token))
            return new TokenInfo();

        return new TokenInfo { Value = token, ExpiryTime = ExpiresAt(context.User) };
    }

    public Task<bool> CanRefreshTokenAsync(HttpContext context) => Task.FromResult(false);

    public Task<bool> RefreshExternalIdpTokenAsync(HttpContext context) => Task.FromResult(false);

    public string? GetUserId(HttpContext context)
        => context.User?.FindFirst(ClaimTypes.Email)?.Value
           ?? context.User?.FindFirst("email")?.Value
           ?? context.User?.Identity?.Name;

    /// <summary>The session's end from its claim; missing or unreadable counts as already expired.</summary>
    public static DateTime ExpiresAt(ClaimsPrincipal? user)
    {
        var raw = user?.FindFirst(PlatformHandoffDefaults.ExpiresClaimType)?.Value;
        return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : DateTime.UtcNow.AddMinutes(-1);
    }
}
