using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Security;
using GovUK.Dfe.FlexForms.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GovUK.Dfe.FlexForms.Web.Pages;

/// <summary>
/// Landing page for a platform handoff from the Ledger, on the target tenant's host. Redeems the single-use code
/// with the API (which checks the host, the tenant and that the user is still a platform SuperAdmin), signs the
/// SuperAdmin in to this tenant and sends them to its admin. Also shows handoff errors and the signed-out page.
/// </summary>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PlatformHandoffModel(IPlatformHandoff handoff, IPlatformHandoffSignIn signIn) : PageModel
{
    internal const string ErrorTempDataKey = "PlatformHandoffError";

    public bool SignedOut { get; private set; }

    public string ErrorMessage { get; private set; } = PlatformHandoffMessages.MissingCode;

    public async Task<IActionResult> OnGetAsync(string? code, bool signedOut, CancellationToken cancellationToken)
    {
        // The code is a credential until it is used: keep it out of any onward Referer.
        Response.Headers["Referrer-Policy"] = "no-referrer";

        if (string.IsNullOrWhiteSpace(code))
        {
            SignedOut = signedOut;
            if (TempData[ErrorTempDataKey] is string message && !string.IsNullOrWhiteSpace(message))
                ErrorMessage = message;
            return Page();
        }

        var redeemed = await handoff.RedeemAsync(code, Request.Host.Value ?? string.Empty, cancellationToken);
        if (!redeemed.IsSuccess)
        {
            ErrorMessage = redeemed.Error ?? PlatformHandoffMessages.RedeemFailed;
            Response.StatusCode = redeemed.StatusCode is 403 ? 403 : 400;
            return Page();
        }

        await signIn.SignInAsync(HttpContext, redeemed.Data!);
        return LocalRedirect("/admin");
    }
}
