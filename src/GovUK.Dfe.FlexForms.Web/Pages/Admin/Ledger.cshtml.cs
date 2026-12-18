using System.Globalization;
using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Configuration;
using GovUK.Dfe.FlexForms.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace GovUK.Dfe.FlexForms.Web.Pages.Admin;

/// <summary>
/// SuperAdmin platform monitoring dashboard ("Ledger"), served at <c>/ledger</c>. Read-only, except "Open admin"
/// (<see cref="OnPostHandoffAsync"/>), which signs the SuperAdmin in to another tenant.
/// The page renders empty sections; <c>wwwroot/js/ledger/ledger.js</c> fills each one from its own JSON
/// handler so a slow section never holds up the others.
/// </summary>
[Authorize(Policy = AdminAccessHelper.CanManagePlatformTenantsPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LedgerModel(ILedgerAdmin ledger, IPlatformHandoff handoff, IOptions<LedgerAzureSignInOptions> azureSignIn) : PageModel
{
    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>The Azure sign-in settings, or null when it is not set up (the button is then not shown).</summary>
    public LedgerAzureSignInOptions? AzureSignIn => azureSignIn.Value.Enabled ? azureSignIn.Value : null;

    /// <summary>What the Ledger's Azure reads point at (resource ids only), for reads made with the user's own Azure sign-in.</summary>
    public async Task<IActionResult> OnGetMonitoringTargetsAsync(CancellationToken cancellationToken) =>
        ToJson(await ledger.GetMonitoringTargetsAsync(cancellationToken));

    public void OnGet()
    {
        DisplayName = User.Identity?.Name ?? "SuperAdmin";
    }

    // Dates arrive as strings: GovUk.Frontend.AspNetCore's date-input binder owns DateOnly and only reads
    // from.Day / from.Month / from.Year, so a DateOnly? parameter here is always null for ?from=yyyy-MM-dd.

    /// <param name="from">First day of a custom range (<c>yyyy-MM-dd</c>); with <paramref name="to"/>, replaces <paramref name="range"/>.</param>
    /// <param name="to">Last day of a custom range, inclusive.</param>
    public async Task<IActionResult> OnGetOverviewAsync(
        string? range,
        bool refresh,
        string? from,
        string? to,
        CancellationToken cancellationToken)
    {
        if (!TryParseDay(from, out var fromDay) || !TryParseDay(to, out var toDay))
            return InvalidDates();
        return ToJson(await ledger.GetOverviewAsync(range, refresh, fromDay, toDay, cancellationToken));
    }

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
        string? from,
        string? to,
        int? take,
        CancellationToken cancellationToken)
    {
        if (!TryParseDay(from, out var fromDay) || !TryParseDay(to, out var toDay))
            return InvalidDates();
        return ToJson(await ledger.GetConfigChangesAsync(tenantId, fromDay, toDay, take, cancellationToken));
    }

    public async Task<IActionResult> OnGetTenantExportAsync(Guid id, bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetTenantExportAsync(id, refresh, cancellationToken));

    public async Task<IActionResult> OnGetDeadLettersAsync(string? topic, string? subscription, int? take, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetDeadLettersAsync(topic ?? string.Empty, subscription ?? string.Empty, take, cancellationToken));

    public async Task<IActionResult> OnGetPrismAsync(bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetPrismAsync(refresh, cancellationToken));

    public async Task<IActionResult> OnGetScanningAsync(bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetScanningAsync(refresh, cancellationToken));

    public async Task<IActionResult> OnGetExpiriesAsync(bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetExpiriesAsync(refresh, cancellationToken));

    public async Task<IActionResult> OnGetSignInsAsync(bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetSignInsAsync(refresh, cancellationToken));

    public async Task<IActionResult> OnGetTenantErrorsAsync(string? range, bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetTenantErrorsAsync(range, refresh, cancellationToken));

    public async Task<IActionResult> OnGetVersionsAsync(bool refresh, CancellationToken cancellationToken) =>
        ToJson(await ledger.GetVersionsAsync(refresh, cancellationToken));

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

    /// <summary>True for a missing value or a <c>yyyy-MM-dd</c> day; false for anything else.</summary>
    internal static bool TryParseDay(string? value, out DateOnly? day)
    {
        day = null;
        if (string.IsNullOrWhiteSpace(value))
            return true;
        if (!DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return false;
        day = parsed;
        return true;
    }

    private static JsonResult InvalidDates() =>
        new(new { error = LedgerMessages.InvalidDates }) { StatusCode = StatusCodes.Status400BadRequest };

    internal static IActionResult ToJson<T>(LedgerSection<T> section) where T : class =>
        section.IsSuccess
            ? new JsonResult(section.Data)
            : new JsonResult(new { error = section.Error }) { StatusCode = section.StatusCode };
}
