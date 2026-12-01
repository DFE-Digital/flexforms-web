using System.Security.Claims;
using GovUK.Dfe.FlexForms.Web.Middleware;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>
/// Signs a test user in with the Web host's own cookie scheme, as DfE Sign-in would after its callback:
/// the same claims, the tenant stamp and an id token. Only the integration test host registers it.
/// Every request after that goes through the real cookie, session, token and permission middleware.
/// </summary>
public static class TestSignIn
{
    public const string Path = "/integration-test/sign-in";

    /// <summary>The identity type the OpenID Connect handler gives a DfE Sign-in user.</summary>
    public const string OidcAuthenticationType = "AuthenticationTypes.Federation";

    public sealed class StartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            // Not app.Map: that moves the path base, and the cookie would be scoped to the sign-in path.
            app.Use((context, nextMiddleware) =>
                context.Request.Path == Path && HttpMethods.IsPost(context.Request.Method)
                    ? SignInAsync(context)
                    : nextMiddleware(context));
            next(app);
        };
    }

    public static FormUrlEncodedContent Form(TestUser user, Guid tenantId) => new(new Dictionary<string, string>
    {
        ["email"] = user.Email,
        ["firstName"] = user.FirstName,
        ["lastName"] = user.LastName,
        ["tenantId"] = tenantId.ToString("D"),
        ["idToken"] = user.IdToken,
    });

    private static async Task SignInAsync(HttpContext context)
    {
        var form = await context.Request.ReadFormAsync();
        var email = form["email"].ToString();
        var firstName = form["firstName"].ToString();
        var lastName = form["lastName"].ToString();
        var tenantId = form["tenantId"].ToString();
        var idToken = form["idToken"].ToString();

        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, email),
            new Claim(ClaimTypes.Email, email),
            new Claim(ClaimTypes.Name, email),
            new Claim(ClaimTypes.GivenName, firstName),
            new Claim(ClaimTypes.Surname, lastName),
            new Claim("sub", email),
            new Claim("email", email),
            new Claim(TenantSessionBindingMiddleware.TenantIdClaimType, tenantId),
        ], OidcAuthenticationType);

        var properties = new AuthenticationProperties();
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "id_token", Value = idToken },
            new AuthenticationToken { Name = "access_token", Value = idToken },
        ]);

        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), properties);
        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }
}
