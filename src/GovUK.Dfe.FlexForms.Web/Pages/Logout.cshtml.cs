using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using GovUK.Dfe.CoreLibs.Security.Configurations;
using GovUK.Dfe.CoreLibs.Security.EntraSso;
using GovUK.Dfe.FlexForms.Api.Client.Security;
using GovUK.Dfe.FlexForms.Web.Security;
using GovUK.Dfe.FlexForms.Web.Services;
using System.Diagnostics.CodeAnalysis;

namespace GovUK.Dfe.FlexForms.Web.Pages;

[ExcludeFromCodeCoverage]
[AllowAnonymous]
public class LogoutModel(
    IOptions<TestAuthenticationOptions> testAuthOptions,
    IOptions<EntraSsoOptions> entraSsoOptions,
    ILogger<LogoutModel> logger,
    IInternalUserTokenStore tokenStore,
    ITokenStateManager tokenStateManager,
    ITestAuthenticationService? testAuthenticationService = null) : PageModel
{
    public IActionResult OnGet()
    {
        if (!User.Identity?.IsAuthenticated ?? true)
        {
            return RedirectToPage("/Applications/Dashboard");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        try
        {
            // Clear OBO JWT + logout flags in Redis before signing out the cookie,
            // otherwise the next login reuses the previous role baked into the cached token.
            try
            {
                await tokenStateManager.ForceCompleteLogoutAsync();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to clear token caches during logout; clearing local OBO token as fallback");
                tokenStore.ClearToken();
            }

            // A SuperAdmin handed off from the Ledger never signed in to this tenant's IdP: clear the local
            // session only, then say so (going to "/" would start this tenant's own sign-in).
            if (PlatformHandoffDefaults.IsHandoff(User))
            {
                logger.LogInformation("Signing out a platform handoff session");
                HttpContext.Session.Clear();
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return Redirect($"{PlatformHandoffDefaults.PagePath}?signedOut=true");
            }

            var interactiveScheme = TenantAuthSchemeSelector.Resolve(
                HttpContext,
                testAuthOptions,
                entraSsoOptions);

            if (interactiveScheme == InteractiveAuthScheme.TestAuthentication && testAuthenticationService != null)
            {
                logger.LogInformation("Signing out from test authentication");
                HttpContext.Session.Clear();
                await testAuthenticationService.SignOutAsync(HttpContext);
                return Redirect(DfESignInOidcPublicUrls.BuildAbsoluteUrl(HttpContext, "/"));
            }

            // Cookie must be signed out explicitly — OIDC HandleSignOutCallbackAsync does not
            // clear it. RedirectUri must stay on the current tenant host (not bootstrap localhost).
            //
            // Entra needs id_token_hint from the cookie auth ticket, so sign out the remote
            // scheme first (reads the token), then clear the cookie in the same response.
            var homeUrl = DfESignInOidcPublicUrls.BuildAbsoluteUrl(HttpContext, "/");
            var signOutProperties = new AuthenticationProperties { RedirectUri = homeUrl };

            if (interactiveScheme == InteractiveAuthScheme.EntraSso)
            {
                logger.LogInformation("Signing out from Entra SSO authentication");

                return SignOut(
                    signOutProperties,
                    EntraSsoDefaults.AuthenticationScheme,
                    CookieAuthenticationDefaults.AuthenticationScheme);
            }

            logger.LogInformation("Signing out from DfE Sign-In OIDC authentication");

            return SignOut(
                signOutProperties,
                CookieAuthenticationDefaults.AuthenticationScheme,
                OpenIdConnectDefaults.AuthenticationScheme);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error during sign out process");
            ModelState.AddModelError(string.Empty, "An error occurred while signing out. Please try again.");
            return Page();
        }
    }
}
