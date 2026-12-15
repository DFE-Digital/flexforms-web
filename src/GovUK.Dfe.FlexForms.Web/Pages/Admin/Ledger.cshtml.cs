using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GovUK.Dfe.FlexForms.Web.Pages.Admin;

/// <summary>
/// SuperAdmin platform monitoring dashboard ("Ledger"), served at <c>/ledger</c>. Read-only.
/// The page renders empty sections; <c>wwwroot/js/ledger/ledger.js</c> fills each one from its own JSON
/// handler so a slow section never holds up the others.
/// </summary>
[Authorize(Policy = AdminAccessHelper.CanManagePlatformTenantsPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LedgerModel(ILedgerAdmin ledger) : PageModel
{
    public string DisplayName { get; private set; } = string.Empty;

    public void OnGet()
    {
        DisplayName = User.Identity?.Name ?? "SuperAdmin";
    }

    /// <param name="from">First day of a custom range (<c>yyyy-MM-dd</c>); with <paramref name="to"/>, replaces <paramref name="range"/>.</param>
    /// <param name="to">Last day of a custom range, inclusive.</param>
    public async Task<IActionResult> OnGetOverviewAsync(
        string? range,
        bool refresh,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken) =>
        ToJson(await ledger.GetOverviewAsync(range, refresh, from, to, cancellationToken));

    public async Task<IActionResult> OnGetTenantsAsync(bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetTenantsAsync(refresh, cancellationToken));

    public async Task<IActionResult> OnGetTenantAsync(Guid id, bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetTenantAsync(id, refresh, cancellationToken));

    public async Task<IActionResult> OnGetHealthAsync(bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetHealthAsync(refresh, cancellationToken));

    internal static IActionResult ToJson<T>(LedgerSection<T> section) where T : class =>
        section.IsSuccess
            ? new JsonResult(section.Data)
            : new JsonResult(new { error = section.Error }) { StatusCode = section.StatusCode };
}
