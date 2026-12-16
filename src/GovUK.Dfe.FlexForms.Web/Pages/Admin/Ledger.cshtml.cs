using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GovUK.Dfe.FlexForms.Web.Pages.Admin;

/// <summary>
/// SuperAdmin platform monitoring dashboard ("Ledger"), served at <c>/ledger</c>. Read-only, except "Open admin"
/// (<see cref="OnPostHandoffAsync"/>), which signs the SuperAdmin in to another tenant.
/// The page renders empty sections; <c>wwwroot/js/ledger/ledger.js</c> fills each one from its own JSON
/// handler so a slow section never holds up the others.
/// </summary>
[Authorize(Policy = AdminAccessHelper.CanManagePlatformTenantsPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LedgerModel(ILedgerAdmin ledger, IPlatformHandoff handoff) : PageModel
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

    public async Task<IActionResult> OnGetMessagingAsync(bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetMessagingAsync(refresh, cancellationToken));

    public async Task<IActionResult> OnGetServicesAsync(bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetServicesAsync(refresh, cancellationToken));

    public async Task<IActionResult> OnGetExceptionsAsync(string? range, bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetExceptionsAsync(range, refresh, cancellationToken));

    /// <param name="tenantId">Only this tenant's changes; empty for every tenant.</param>
    public async Task<IActionResult> OnGetConfigChangesAsync(
        Guid? tenantId,
        DateOnly? from,
        DateOnly? to,
        int? take,
        CancellationToken cancellationToken) =>
        ToJson(await ledger.GetConfigChangesAsync(tenantId, from, to, take, cancellationToken));

    public async Task<IActionResult> OnGetTenantExportAsync(Guid id, bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetTenantExportAsync(id, refresh, cancellationToken));

    /// <summary>
    /// "Open admin" on a tenant: gets a single-use handoff code from the API and sends this (new) tab to the
    /// tenant's own host, where <c>/platform-handoff</c> redeems it and signs the SuperAdmin in.
    /// </summary>
    public async Task<IActionResult> OnPostHandoffAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var ticket = await handoff.CreateAsync(tenantId, cancellationToken);
        if (!ticket.IsSuccess)
        {
            TempData[PlatformHandoffModel.ErrorTempDataKey] = ticket.Error;
            return LocalRedirect(PlatformHandoffDefaults.PagePath);
        }

        return Redirect(HandoffUrl(Request, ticket.Data!));
    }

    /// <summary>
    /// The target's landing page with this request's scheme, and this request's port when the hostname has none
    /// (local runs on one port for every tenant). The hostname comes from the API's TenantHostnames and has
    /// already been checked to be a bare host.
    /// </summary>
    internal static string HandoffUrl(HttpRequest request, PlatformHandoffTicket ticket)
    {
        var host = ticket.Hostname.Contains(':') || request.Host.Port is null
            ? ticket.Hostname
            : $"{ticket.Hostname}:{request.Host.Port}";
        return $"{request.Scheme}://{host}{PlatformHandoffDefaults.PagePath}?code={Uri.EscapeDataString(ticket.Code)}";
    }

    internal static IActionResult ToJson<T>(LedgerSection<T> section) where T : class =>
        section.IsSuccess
            ? new JsonResult(section.Data)
            : new JsonResult(new { error = section.Error }) { StatusCode = section.StatusCode };
}
