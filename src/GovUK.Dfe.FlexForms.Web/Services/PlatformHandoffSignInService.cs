using System.Globalization;
using System.Security.Claims;
using GovUK.Dfe.CoreLibs.Security.Configurations;
using GovUK.Dfe.CoreLibs.Security.EntraSso;
using GovUK.Dfe.FlexForms.Api.Client.Security;
using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Middleware;
using GovUK.Dfe.FlexForms.Web.Security;
using GovUK.Dfe.FlexForms.Web.Tenancy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace GovUK.Dfe.FlexForms.Web.Services;

/// <summary>Signs a SuperAdmin in to the current tenant from a redeemed platform handoff, and out again.</summary>
public interface IPlatformHandoffSignIn
{
    Task SignInAsync(HttpContext httpContext, PlatformHandoffSession session);

    Task SignOutAsync(HttpContext httpContext);
}

/// <summary>
/// A handed-off session is an ordinary FlexForms cookie session bound to this tenant (<c>tenant_id</c>), marked
/// with <see cref="PlatformHandoffDefaults.MarkerClaimType"/>, whose subject token is the API's handoff
/// assertion. It never touches this tenant's IdP, so it works whatever sign-in method the tenant uses.
/// </summary>
public sealed class PlatformHandoffSignInService(
    ITenantRequestContext tenantRequestContext,
    ICacheManager cacheManager,
    IOptions<TestAuthenticationOptions> testAuthOptions,
    IOptions<EntraSsoOptions> entraSsoOptions,
    ILogger<PlatformHandoffSignInService> logger) : IPlatformHandoffSignIn
{
    public async Task SignInAsync(HttpContext httpContext, PlatformHandoffSession session)
    {
        var tenantId = tenantRequestContext.TenantId
            ?? throw new InvalidOperationException("A platform handoff needs a resolved tenant.");

        // Start clean: whatever was signed in on this host before (another user, an old session) goes.
        await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        httpContext.Session.Clear();

        // A logout flag or cached API token left from an earlier session on this tenant would end or skew this one.
        await cacheManager.ClearLogoutFlagAsync(session.Email);
        await cacheManager.ClearAllTokenCachesAsync(session.Email);

        var expires = session.ExpiresAtUtc.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, session.Name),
                new Claim(ClaimTypes.Email, session.Email),
                new Claim(ClaimTypes.NameIdentifier, session.Email),
                new Claim("sub", session.Email),
                new Claim("email", session.Email),
                new Claim(TenantSessionBindingMiddleware.TenantIdClaimType, tenantId.ToString()),
                new Claim(PlatformHandoffDefaults.MarkerClaimType, "true"),
                new Claim(PlatformHandoffDefaults.ExpiresClaimType, expires)
            ],
            PlatformHandoffDefaults.AuthenticationType);

        var properties = new AuthenticationProperties
        {
            IsPersistent = false,
            AllowRefresh = true,
            ExpiresUtc = session.ExpiresAtUtc
        };
        properties.StoreTokens([new AuthenticationToken { Name = "id_token", Value = session.Assertion }]);

        // Test Authentication tenants authenticate from the session, not the cookie.
        if (TenantAuthSchemeSelector.Resolve(httpContext, testAuthOptions, entraSsoOptions) == InteractiveAuthScheme.TestAuthentication)
        {
            httpContext.Session.SetString("TestAuth:Email", session.Email);
            httpContext.Session.SetString("TestAuth:Token", session.Assertion);
            httpContext.Session.SetString("TestAuth:TenantId", tenantId.ToString());
            httpContext.Session.SetString(PlatformHandoffDefaults.SessionFlagKey, "true");
            httpContext.Session.SetString(PlatformHandoffDefaults.SessionExpiresKey, expires);
        }

        await httpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties);

        logger.LogWarning(
            "Platform handoff: SuperAdmin {Email} signed in to tenant {TenantId} until {ExpiresAtUtc:O}",
            session.Email,
            tenantId,
            session.ExpiresAtUtc);
    }

    public async Task SignOutAsync(HttpContext httpContext)
    {
        httpContext.Session.Clear();
        await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
